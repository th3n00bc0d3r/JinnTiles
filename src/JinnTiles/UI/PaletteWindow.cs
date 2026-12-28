using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using JinnTiles.Core;
using JinnTiles.Native;

namespace JinnTiles.UI;

/// <summary>A tile the user is pointing at.</summary>
internal readonly record struct Target(Layout Layout, int Zone);

/// <summary>
/// The layout menu that opens beside the icon. While a window is being dragged Windows sends us no
/// mouse events, so pointing is worked out from the cursor position in every mode.
/// </summary>
internal sealed class PaletteWindow : FloatingWindow
{
    const double Shade = 26, Pad = 14, Header = 40, CardW = 124, CardH = 78, Space = 10, Inner = 9;
    const int Columns = 2;

    sealed record Card(Layout Layout, Rect Bounds, Rect Screen, Border Face, Border[] Zones, ScaleTransform Scale);

    readonly ScaleTransform _panelScale = new(1, 1);
    readonly Border _panel;
    readonly Canvas _canvas = new();
    readonly Image _icon = new() { Width = 18, Height = 18 };
    readonly TextBlock _title = Theme.Label("", 13, Theme.Text, strong: true);
    readonly TextBlock _hint = Theme.Label("", 12, Theme.Muted);
    readonly List<Card> _cards = [];
    TileSession? _session;
    string _idleHint = "";
    Target? _hover;

    public bool IsOpen { get; private set; }

    public PaletteWindow()
    {
        _panel = new Border
        {
            Background = Theme.Panel, BorderBrush = Theme.Line, BorderThickness = new(1), CornerRadius = new(16),
            Margin = new(Shade), Effect = Theme.Shadow(22, .5), Child = _canvas, RenderTransform = _panelScale, Opacity = 0,
        };
        Content = _panel;
    }

    public void Open(OrbWindow orb, nint hwnd, Settings settings, TileSession? session, bool dragging)
    {
        IsOpen = true;
        _hover = null;
        _session = session;
        _idleHint = dragging ? "Drop on a tile" : "Choose a tile";

        var d = orb.Display;
        int rows = (settings.Layouts.Count + Columns - 1) / Columns;
        double w = 2 * Pad + Columns * CardW + (Columns - 1) * Space + 2;
        double h = 2 * Pad + Header + rows * CardH + (rows - 1) * Space + 2;
        Build(settings.Layouts, d, WindowCatalog.Icon(hwnd), Win32.Text(hwnd), w - 2);

        // Open towards the middle of the screen so the menu always fits.
        double s = d.Scale;
        bool left = orb.Center.X > (d.Work.Left + d.Work.Right) / 2;
        int pw = (int)((w + 2 * Shade) * s), ph = (int)((h + 2 * Shade) * s), gap = (int)((40 - Shade) * s);
        int x = left ? orb.Center.X - gap - pw : orb.Center.X + gap;
        int y = Math.Clamp(orb.Center.Y - ph / 2, d.Work.Top, Math.Max(d.Work.Top, d.Work.Bottom - ph));
        Place(new(x, y, x + pw, y + ph), s);
        _panel.RenderTransformOrigin = new(left ? 1 : 0, Math.Clamp((orb.Center.Y - y) / (double)ph, 0, 1));
        if (!IsVisible) Show();

        _panelScale.ScaleTo(1, 300, Motion.Spring, from: .8);
        _panel.To(OpacityProperty, 1, 140);
        for (int i = 0; i < _cards.Count; i++)
        {
            _cards[i].Face.To(OpacityProperty, 1, 180, delay: 25 * i, from: 0);
            _cards[i].Scale.ScaleTo(1, 300, Motion.Spring, 25 * i, from: .85);
        }
    }

    public void Dismiss()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _panelScale.ScaleTo(.92, 130);
        _panel.To(OpacityProperty, 0, 130, done: () => { if (!IsOpen) Hide(); });
    }

    /// <summary>True on the menu itself, or within a small margin around it.</summary>
    public bool IsNear(PxPoint p, double slack = 0) =>
        IsOpen && Area.Contains(p, (int)((slack - Shade) * Scale));

    public Target? Point(PxPoint cursor)
    {
        var p = ToLocal(cursor);
        p.Offset(-Shade - 1, -Shade - 1);
        var card = _cards.Find(c => c.Bounds.Contains(p));
        Target? hover = null;
        if (card != null)
        {
            // Clamped so the card's border counts as its nearest tile and nothing falls in between.
            double fx = Math.Clamp((p.X - card.Screen.X) / card.Screen.Width, 0, .9999);
            double fy = Math.Clamp((p.Y - card.Screen.Y) / card.Screen.Height, 0, .9999);
            int zone = card.Layout.ZoneAt(fx, fy);
            if (zone >= 0) hover = new(card.Layout, zone);
        }
        if (hover != _hover) { _hover = hover; Highlight(); }
        return hover;
    }

    void Highlight()
    {
        foreach (var c in _cards)
        {
            bool on = _hover is { } t && ReferenceEquals(t.Layout, c.Layout);
            c.Face.Background = on ? Theme.CardHover : Theme.Card;
            c.Scale.ScaleTo(on ? 1.05 : 1, 180);
            for (int i = 0; i < c.Zones.Length; i++) c.Zones[i].Background = on && _hover!.Value.Zone == i ? Theme.Ember : Theme.Tile;
        }
        _hint.Text = _hover?.Layout.Name ?? _idleHint;
    }

    void Build(List<Layout> layouts, Display display, ImageSource? icon, string title, double width)
    {
        _canvas.Children.Clear();
        _cards.Clear();
        _icon.Source = icon;
        _title.Text = title.Length > 0 ? title : "Window";
        _hint.Text = _idleHint;
        double textX = icon != null ? Pad + 28 : Pad + 2;
        if (icon != null) _canvas.Children.Add(_icon.At(Pad + 2, Pad + 7, 18, 18));
        _canvas.Children.Add(_title.At(textX, Pad - 2, width - textX - Pad, 18));
        _canvas.Children.Add(_hint.At(textX, Pad + 15, width - textX - Pad, 17));

        double aspect = display.Work.Width / (double)display.Work.Height;
        for (int i = 0; i < layouts.Count; i++)
        {
            var layout = layouts[i];
            var bounds = new Rect(Pad + i % Columns * (CardW + Space), Pad + Header + i / Columns * (CardH + Space), CardW, CardH);
            double sw = CardW - 2 * Inner, sh = CardH - 2 * Inner;
            if (sw / sh > aspect) sw = sh * aspect; else sh = sw / aspect;
            var screen = new Rect(bounds.X + (CardW - sw) / 2, bounds.Y + (CardH - sh) / 2, sw, sh);

            var tiles = new Canvas();
            var zones = new Border[layout.Zones.Count];
            for (int z = 0; z < zones.Length; z++)
            {
                var zone = layout.Zones[z];
                zones[z] = new Border { Background = Theme.Tile, CornerRadius = new(4) }
                    .At(screen.X - bounds.X + zone.X * sw + 1.5, screen.Y - bounds.Y + zone.Y * sh + 1.5, zone.W * sw - 3, zone.H * sh - 3);
                if (_session?.Layout.Name == layout.Name && _session.Windows.TryGetValue(z, out nint used))
                    zones[z].Child = new Image { Source = WindowCatalog.Icon(used), Width = 16, Height = 16 };
                tiles.Children.Add(zones[z]);
            }
            var scale = new ScaleTransform(1, 1);
            var face = new Border
            {
                Background = Theme.Card, CornerRadius = new(9), Child = tiles, RenderTransform = scale, RenderTransformOrigin = new(.5, .5),
            }.At(bounds.X, bounds.Y, CardW, CardH);
            _canvas.Children.Add(face);
            _cards.Add(new(layout, bounds, screen, face, zones, scale));
        }
    }
}
