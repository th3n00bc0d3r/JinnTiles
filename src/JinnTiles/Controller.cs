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
/// Connects the pieces: a window is dragged to the icon, the palette opens, pointing at a tile
/// previews it, dropping places the window, and the assistant offers windows for the other tiles.
/// </summary>
internal sealed class Controller : IDisposable
{
    const int EscapeHotkey = 1;
    static readonly TimeSpan LeaveDelay = TimeSpan.FromMilliseconds(280);

    readonly Settings _settings;
    readonly OrbWindow _orb;
    readonly PaletteWindow _palette = new();
    readonly PreviewWindow _preview = new();
    readonly WindowEvents _events = new();
    readonly Menu _menu;
    readonly DispatcherTimer _fullscreenCheck;
    readonly Dictionary<nint, TileSession> _sessions = []; // by monitor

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
        _orb = new OrbWindow(settings);
        _menu = new Menu(settings);
        _orb.Clicked += OnOrbClicked;
        _orb.MoveStarted += CloseAll;
        _orb.MenuRequested += () => { CloseAll(); Win32.SetForegroundWindow(_orb.Handle); _menu.ShowAtCursor(); };
        _menu.Quit += () => Application.Current.Shutdown();
        _menu.ResetIcon += () =>
        {
            (settings.IconMonitor, settings.IconX, settings.IconY) = (null, 1, .5);
            settings.Save();
            _orb.Restore();
        };
        _events.DragStarted += OnDragStarted;
        _events.DragEnded += OnDragEnded;
        _events.ForegroundChanged += HideForFullscreen;
        HwndSource.FromHwnd(_orb.Handle).AddHook(OnMessage);
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;

        // Apps can go fullscreen without a focus change, so look now and then as well.
        _fullscreenCheck = new(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => HideForFullscreen(), Application.Current.Dispatcher);
        _orb.Show();
        HideForFullscreen();
    }

    // ---- Dragging a window ------------------------------------------------------------------

    void OnDragStarted(nint hwnd)
    {
        CloseAll();
        if (_busy || !_orb.IsVisible || !WindowCatalog.IsTileable(hwnd)) return;
        _dragged = hwnd;
        Win32.GetWindowRect(hwnd, out _dragOrigin);
        Tick(true);
    }

    void OnDragEnded(nint hwnd)
    {
        if (_dragged == 0) return;
        _dragged = 0;
        _orb.Approach(null);
        var cursor = Win32.Cursor();
        bool cancelled = Win32.IsDown(Win32.VK_ESCAPE);
        if (!_palette.IsOpen || cancelled) { CloseAll(); return; }

        if (_palette.Point(cursor) is { } target) _ = PlaceAsync(target, hwnd);
        else if (_orb.Hit(cursor) || _palette.IsNear(cursor)) WaitForClick(); // Dropped on the icon: keep the menu open.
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
            if (!Win32.IsWindow(_dragged) || IsResize(_dragged)) { _dragged = 0; _orb.Approach(null); CloseAll(); return; }
            _orb.Approach(cursor);
            if (!_palette.IsOpen && _orb.Hit(cursor)) OpenPalette(_dragged, dragging: true);
        }
        else if (ClickedOutside(cursor)) { CloseAll(); return; }

        if (!_palette.IsOpen) return;
        if (_palette.Point(cursor) is { } target) _preview.Show(target, _orb.Display, Gap(_orb.Display), _subject);
        else _preview.Dismiss();

        if (_dragged == 0) return;
        if (_palette.IsNear(cursor, 28) || _orb.Hit(cursor, 1.8)) _leftAt = null;
        else if (DateTime.UtcNow - (_leftAt ??= DateTime.UtcNow) > LeaveDelay) { _palette.Dismiss(); _preview.Dismiss(); }
    }

    bool ClickedOutside(PxPoint cursor)
    {
        bool down = Win32.IsDown(Win32.VK_LBUTTON) || Win32.IsDown(Win32.VK_RBUTTON);
        bool pressed = down && !_wasDown;
        _wasDown = down;
        return pressed && !_palette.IsNear(cursor) && !_orb.Hit(cursor) && !(_assist?.Area.Contains(cursor) ?? false);
    }

    // ---- Palette ----------------------------------------------------------------------------

    void OpenPalette(nint hwnd, bool dragging)
    {
        ReloadLayouts();
        _subject = hwnd;
        _leftAt = null;
        _palette.Open(_orb, hwnd, _settings, CurrentSession(_orb.Display), dragging);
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

    void OnOrbClicked()
    {
        if (_palette.IsOpen || _assist != null) { CloseAll(); return; }
        if (_busy) return;
        nint front = Win32.GetForegroundWindow();
        if (!WindowCatalog.IsTileable(front)) front = WindowCatalog.List().FirstOrDefault(h => !Win32.IsIconic(h));
        if (front == 0) _orb.Refuse(); else OpenPalette(front, dragging: false);
    }

    // ---- Placing windows --------------------------------------------------------------------

    async Task PlaceAsync(Target target, nint hwnd)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var display = _orb.Display;
            CloseAll();
            var session = CurrentSession(display);
            if (session == null || !SameLayout(session.Layout, target.Layout))
                _sessions[display.Handle] = session = new(target.Layout, display.Handle);

            await Task.Delay(30); // Let Windows finish its own end-of-drag work, such as edge snapping.
            if (!await FillAsync(session, target.Zone, hwnd, display)) return;
            if (_settings.SuggestWindows) Suggest(session, display);
        }
        finally { _busy = false; }
    }

    async Task<bool> FillAsync(TileSession session, int zone, nint hwnd, Display display)
    {
        if (!await WindowTiler.MoveAsync(hwnd, session.Layout.Zones[zone].Resolve(display.Work, Gap(display)))) { _orb.Refuse(); return false; }
        session.Assign(zone, hwnd);
        Win32.SetForegroundWindow(hwnd);
        _orb.Pulse();
        return true;
    }

    void Suggest(TileSession session, Display display)
    {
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
            try { if (await FillAsync(session, zone, hwnd, display)) Suggest(session, display); }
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
        if (on) Win32.RegisterHotKey(_orb.Handle, EscapeHotkey, 0, Win32.VK_ESCAPE);
        else Win32.UnregisterHotKey(_orb.Handle, EscapeHotkey);
    }

    nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == Win32.WM_HOTKEY && wParam == EscapeHotkey) { CloseAll(); handled = true; }
        return 0;
    }

    void HideForFullscreen()
    {
        bool hide = WindowCatalog.IsFullscreen(Win32.GetForegroundWindow(), _orb.Display);
        if (hide && _orb.IsVisible) { CloseAll(); _orb.Hide(); }
        else if (!hide && !_orb.IsVisible) _orb.Show();
    }

    void OnDisplaysChanged(object? sender, EventArgs e) =>
        Application.Current.Dispatcher.BeginInvoke(() => { CloseAll(); _sessions.Clear(); _orb.Restore(); });

    public void Dispose()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        _fullscreenCheck.Stop();
        HoldEscape(false);
        _events.Dispose();
        _menu.Dispose();
    }
}
