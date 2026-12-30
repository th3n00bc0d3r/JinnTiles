using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using JinnTiles.Core;
using JinnTiles.Native;
using JinnTiles.UI;
using Microsoft.Win32;

namespace JinnTiles;

/// <summary>
/// Connects the pieces: a window is dragged to a monitor's icon, the palette opens, pointing at a tile
/// previews it, dropping places the window, and the assistant offers windows for the other tiles.
/// </summary>
internal sealed class Controller : IDisposable
{
    const int EscapeHotkey = 1;
    static readonly TimeSpan LeaveDelay = TimeSpan.FromMilliseconds(280);

    readonly Settings _settings;
    readonly List<OrbWindow> _orbs = []; // one per monitor
    readonly PaletteWindow _palette = new();
    readonly PreviewWindow _preview = new();
    readonly WindowEvents _events = new();
    readonly Menu _menu;
    readonly DispatcherTimer _fullscreenCheck;
    readonly Dictionary<nint, TileSession> _sessions = []; // by monitor

    OrbWindow _active = null!; // icon the open windows belong to; set by SyncOrbs
    AssistWindow? _assist;
    nint _dragged;          // window in a drag right now, or 0
    PxRect _dragOrigin;
    nint _subject;          // window the palette is open for
    DateTime? _leftAt;
    bool _ticking, _wasDown, _busy, _escapeHeld;
    DateTime _layoutsRead = LayoutsChanged();

    public Controller(Settings settings)
    {
        _settings = settings;
        _menu = new Menu(settings);
        _menu.Quit += () => Application.Current.Shutdown();
        _menu.ResetIcon += () =>
        {
            settings.ResetIcons();
            settings.Save();
            SyncOrbs();
        };
        _events.DragStarted += OnDragStarted;
        _events.DragEnded += OnDragEnded;
        _events.ForegroundChanged += HideForFullscreen;
        HwndSource.FromHwnd(_palette.Handle).AddHook(OnMessage);
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;

        // Apps can go fullscreen without a focus change, so look now and then as well.
        _fullscreenCheck = new(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => HideForFullscreen(), Application.Current.Dispatcher);
        SyncOrbs();
    }

    // ---- Icons ------------------------------------------------------------------------------

    /// <summary>Gives every connected monitor one icon, in its saved place.</summary>
    void SyncOrbs()
    {
        var displays = Display.All();
        if (displays.Count == 0) displays.Add(Display.At(default));

        foreach (var orb in _orbs.Where(o => displays.All(d => d.Name != o.Display.Name)).ToList())
        {
            _orbs.Remove(orb);
            orb.Close();
        }
        foreach (var d in displays)
        {
            if (_orbs.Find(o => o.Display.Name == d.Name) is { } orb) orb.Restore(d);
            else _orbs.Add(CreateOrb(d));
        }
        if (!_orbs.Contains(_active)) _active = _orbs[0];
        HideForFullscreen(); // Also shows the new icons.
    }

    OrbWindow CreateOrb(Display display)
    {
        var orb = new OrbWindow(_settings, display);
        orb.Clicked += () => OnOrbClicked(orb);
        orb.MoveStarted += CloseAll;
        orb.MenuRequested += () => { CloseAll(); Win32.SetForegroundWindow(orb.Handle); _menu.ShowAtCursor(); };
        return orb;
    }

    OrbWindow? OrbAt(PxPoint p) => _orbs.Find(o => o.IsVisible && o.Hit(p));

    void Approach(PxPoint? cursor)
    {
        foreach (var orb in _orbs) orb.Approach(cursor);
    }

    // ---- Dragging a window ------------------------------------------------------------------

    void OnDragStarted(nint hwnd)
    {
        CloseAll();
        if (_busy || !_orbs.Exists(o => o.IsVisible) || !WindowCatalog.IsTileable(hwnd)) return;
        _dragged = hwnd;
        Win32.GetWindowRect(hwnd, out _dragOrigin);
        Tick(true);
    }

    void OnDragEnded(nint hwnd)
    {
        if (_dragged == 0) return;
        _dragged = 0;
        Approach(null);
        var cursor = Win32.Cursor();
        bool cancelled = Win32.IsDown(Win32.VK_ESCAPE);
        if (!_palette.IsOpen || cancelled) { CloseAll(); return; }

        if (_palette.Point(cursor) is { } target) _ = PlaceAsync(target, hwnd);
        else if (_active.Hit(cursor) || _palette.IsNear(cursor)) WaitForClick(); // Dropped on the icon: keep the menu open.
        else CloseAll();
    }

    /// <summary>Resizing raises the same events as moving, but keeps two opposite edges' anchors still.</summary>
    bool IsResize(nint hwnd)
    {
        Win32.GetWindowRect(hwnd, out var r);
        var o = _dragOrigin;
        return (r.Width != o.Width || r.Height != o.Height)
            && (r.Left == o.Left || r.Right == o.Right) && (r.Top == o.Top || r.Bottom == o.Bottom);
    }

    // ---- Per-frame pointing -----------------------------------------------------------------

    void Tick(bool on)
    {
        if (on == _ticking) return;
        _ticking = on;
        if (on) CompositionTarget.Rendering += OnFrame; else CompositionTarget.Rendering -= OnFrame;
    }

    void OnFrame(object? sender, EventArgs e)
    {
        var cursor = Win32.Cursor();
        if (_dragged != 0)
        {
            if (!Win32.IsWindow(_dragged) || IsResize(_dragged)) { _dragged = 0; Approach(null); CloseAll(); return; }
            Approach(cursor);
            if (OrbAt(cursor) is { } orb && (!_palette.IsOpen || orb != _active)) OpenPalette(orb, _dragged, dragging: true);
        }
        else if (ClickedOutside(cursor)) { CloseAll(); return; }

        if (!_palette.IsOpen) return;
        if (_palette.Point(cursor) is { } target) _preview.Show(target, _active.Display, Gap(_active.Display), _subject);
        else _preview.Dismiss();

        if (_dragged == 0) return;
        if (_palette.IsNear(cursor, 28) || _active.Hit(cursor, 1.8)) _leftAt = null;
        else if (DateTime.UtcNow - (_leftAt ??= DateTime.UtcNow) > LeaveDelay) { _palette.Dismiss(); _preview.Dismiss(); }
    }

    bool ClickedOutside(PxPoint cursor)
    {
        bool down = Win32.IsDown(Win32.VK_LBUTTON) || Win32.IsDown(Win32.VK_RBUTTON);
        bool pressed = down && !_wasDown;
        _wasDown = down;
        return pressed && !_palette.IsNear(cursor) && OrbAt(cursor) == null && !(_assist?.Area.Contains(cursor) ?? false);
    }

    // ---- Palette ----------------------------------------------------------------------------

    void OpenPalette(OrbWindow orb, nint hwnd, bool dragging)
    {
        ReloadLayouts();
        _preview.Dismiss(); // It may still be on another monitor.
        _active = orb;
        _subject = hwnd;
        _leftAt = null;
        _palette.Open(orb, hwnd, _settings, CurrentSession(orb.Display), dragging);
        if (!dragging) WaitForClick();
    }

    void WaitForClick()
    {
        _wasDown = true; // Ignore the press that is still going on.
        HoldEscape(true);
        _palette.PreviewMouseLeftButtonUp -= OnPaletteClick;
        _palette.PreviewMouseLeftButtonUp += OnPaletteClick;
        Tick(true);
    }

    void OnPaletteClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_dragged == 0 && _palette.IsOpen && _palette.Point(Win32.Cursor()) is { } target) _ = PlaceAsync(target, _subject);
    }

    void OnOrbClicked(OrbWindow orb)
    {
        bool open = _palette.IsOpen || _assist != null;
        CloseAll();
        if (open && orb == _active) return;
        if (_busy) return;
        nint front = Win32.GetForegroundWindow();
        if (!WindowCatalog.IsTileable(front)) front = WindowCatalog.List().FirstOrDefault(h => !Win32.IsIconic(h));
        if (front == 0) orb.Refuse(); else OpenPalette(orb, front, dragging: false);
    }

    // ---- Placing windows --------------------------------------------------------------------

    async Task PlaceAsync(Target target, nint hwnd)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var orb = _active;
            var display = orb.Display;
            CloseAll();
            var session = CurrentSession(display);
            if (session == null || !SameLayout(session.Layout, target.Layout))
                _sessions[display.Handle] = session = new(target.Layout, display.Handle);

            await Task.Delay(30); // Let Windows finish its own end-of-drag work, such as edge snapping.
            if (!await FillAsync(session, target.Zone, hwnd, orb)) return;
            if (_settings.SuggestWindows) Suggest(session, orb);
        }
        finally { _busy = false; }
    }

    async Task<bool> FillAsync(TileSession session, int zone, nint hwnd, OrbWindow orb)
    {
        var display = orb.Display;
        if (!await WindowTiler.MoveAsync(hwnd, session.Layout.Zones[zone].Resolve(display.Work, Gap(display)))) { orb.Refuse(); return false; }
        session.Assign(zone, hwnd);
        Win32.SetForegroundWindow(hwnd);
        orb.Pulse();
        return true;
    }

    void Suggest(TileSession session, OrbWindow orb)
    {
        var display = orb.Display;
        int zone = session.FirstEmpty();
        if (zone < 0 || _dragged != 0) return;
        var windows = WindowCatalog.List().Except(session.Windows.Values).ToList();
        if (windows.Count == 0) return;

        var assist = _assist = new AssistWindow(session.Layout.Zones[zone].Resolve(display.Work, Gap(display)), display.Scale, windows);
        assist.Dismissed += CloseAll;
        assist.Chosen += async hwnd =>
        {
            if (_busy) return;
            _busy = true;
            CloseAll();
            try { if (await FillAsync(session, zone, hwnd, orb)) Suggest(session, orb); }
            finally { _busy = false; }
        };
        _wasDown = true;
        HoldEscape(true);
        Tick(true);
    }

    // ---- Shared state -----------------------------------------------------------------------

    void CloseAll()
    {
        _palette.Dismiss();
        _preview.Dismiss();
        _assist?.Dismiss();
        _assist = null;
        HoldEscape(false);
        if (_dragged == 0) Tick(false);
    }

    int Gap(Display d) => (int)Math.Round(_settings.Gap * d.Scale);

    static bool SameLayout(Layout a, Layout b) => a.Name == b.Name && a.Zones.SequenceEqual(b.Zones);

    TileSession? CurrentSession(Display d)
    {
        if (!_sessions.TryGetValue(d.Handle, out var s)) return null;
        s.Prune(d.Work, Gap(d));
        return s.Windows.Count > 0 ? s : null;
    }

    static DateTime LayoutsChanged() => File.GetLastWriteTimeUtc(Settings.FilePath);

    /// <summary>Picks up layouts edited in the settings file without a restart.</summary>
    void ReloadLayouts()
    {
        var changed = LayoutsChanged();
        if (changed == _layoutsRead) return;
        _layoutsRead = changed;
        _settings.Layouts = Settings.Load().Layouts;
    }

    /// <summary>Our windows never have focus, so Esc is borrowed as a hotkey only while one is open.</summary>
    void HoldEscape(bool on)
    {
        if (on == _escapeHeld) return;
        _escapeHeld = on;
        if (on) Win32.RegisterHotKey(_palette.Handle, EscapeHotkey, 0, Win32.VK_ESCAPE);
        else Win32.UnregisterHotKey(_palette.Handle, EscapeHotkey);
    }

    nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == Win32.WM_HOTKEY && wParam == EscapeHotkey) { CloseAll(); handled = true; }
        return 0;
    }

    void HideForFullscreen()
    {
        nint front = Win32.GetForegroundWindow();
        foreach (var orb in _orbs)
        {
            bool hide = WindowCatalog.IsFullscreen(front, orb.Display);
            if (hide && orb.IsVisible) { if (orb == _active) CloseAll(); orb.Hide(); }
            else if (!hide && !orb.IsVisible) orb.Show();
        }
    }

    void OnDisplaysChanged(object? sender, EventArgs e) =>
        Application.Current.Dispatcher.BeginInvoke(() => { CloseAll(); _sessions.Clear(); SyncOrbs(); });

    public void Dispose()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        _fullscreenCheck.Stop();
        HoldEscape(false);
        _events.Dispose();
        _menu.Dispose();
    }
}
