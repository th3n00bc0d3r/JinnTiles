using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using JinnTiles.Core;
using JinnTiles.Native;

namespace JinnTiles.UI;

/// <summary>
/// Fills an empty tile with live previews of the other open windows. It is an opaque window because
/// DWM does not draw live previews into WPF's per-pixel transparent ones.
/// </summary>
internal sealed class AssistWindow : FloatingWindow
{
    const double Pad = 20, Header = 50, Space = 12, Caption = 34, MinCard = 210;

    static readonly DependencyProperty FadeProperty = DependencyProperty.Register("Fade", typeof(double), typeof(AssistWindow),
        new PropertyMetadata(0.0, (o, e) => Win32.SetLayeredWindowAttributes(((AssistWindow)o).Handle, 0, (byte)Math.Clamp((double)e.NewValue * 255, 0, 255), 2)));

    readonly List<nint> _thumbnails = [];
    bool _closing;

    public event Action<nint>? Chosen;
    public event Action? Dismissed;

    public AssistWindow(PxRect area, double scale, List<nint> windows) : base(transparent: false, extraExStyle: Win32.WS_EX_LAYERED)
    {
        int round = 2;
        Win32.DwmSetWindowAttribute(Handle, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, 4);
        Win32.SetLayeredWindowAttributes(Handle, 0, 0, 2);
        Place(area, scale);

        double w = area.Width / scale, h = area.Height / scale;
        int columns = Math.Max(1, (int)((w - 2 * Pad + Space) / (MinCard + Space)));
        columns = Math.Min(columns, Math.Max(1, (int)Math.Ceiling(Math.Sqrt(windows.Count))));
        double cardW = Math.Min(340, (w - 2 * Pad - (columns - 1) * Space) / columns), cardH = Caption + cardW * .6;
        int rows = Math.Max(1, (int)((h - Header - Pad + Space) / (cardH + Space)));
        var visible = windows.Take(columns * rows).ToList();
        columns = Math.Min(columns, visible.Count);
        int used = (visible.Count + columns - 1) / columns;

        var canvas = new Canvas();
        int more = windows.Count - visible.Count;
        canvas.Children.Add(Theme.Label(more > 0 ? $"Fill this tile ({more} more not shown)" : "Fill this tile", 15, Theme.Text, strong: true).At(Pad, 12, w - 2 * Pad - 36, 28));
        canvas.Children.Add(CloseButton().At(w - Pad - 26, 12, 30, 28));

        double x0 = (w - columns * cardW - (columns - 1) * Space) / 2;
        double y0 = Header + Math.Max(0, (h - Header - Pad - used * cardH - (used - 1) * Space) / 2);
        for (int i = 0; i < visible.Count; i++)
        {
            var at = new Rect(x0 + i % columns * (cardW + Space), y0 + i / columns * (cardH + Space), cardW, cardH);
            canvas.Children.Add(Card(visible[i], at));
        }
        Content = canvas;
        Show();
        this.To(FadeProperty, 1, 200);
    }

    Border Card(nint hwnd, Rect at)
    {
        var icon = WindowCatalog.Icon(hwnd);
        var row = new DockPanel { Height = Caption - 6, Margin = new(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top };
        if (icon != null) row.Children.Add(new Image { Source = icon, Width = 16, Height = 16, Margin = new(0, 0, 8, 0) });
        row.Children.Add(Theme.Label(Win32.Text(hwnd), 12, Theme.Text));

        var body = new Grid { Children = { row } };
        var room = new Rect(at.X + 8, at.Y + Caption, at.Width - 16, at.Height - Caption - 8);
        // Minimized windows have no live picture, so they get their icon instead.
        if (Win32.IsIconic(hwnd) || !AddThumbnail(hwnd, room))
            body.Children.Add(new Image { Source = icon, Width = 40, Height = 40, Margin = new(0, Caption - 8, 0, 0) });

        var card = new Border
        {
            Background = Theme.Card, BorderBrush = Brushes.Transparent, BorderThickness = new(2), CornerRadius = new(10),
            Child = body, Cursor = Cursors.Hand,
        }.At(at.X, at.Y, at.Width, at.Height);
        AutomationProperties.SetName(card, Win32.Text(hwnd));
        card.MouseEnter += (_, _) => { card.Background = Theme.CardHover; card.BorderBrush = Theme.Ember; };
        card.MouseLeave += (_, _) => { card.Background = Theme.Card; card.BorderBrush = Brushes.Transparent; };
        card.MouseLeftButtonUp += (_, _) => { if (!_closing) Chosen?.Invoke(hwnd); };
        return card;
    }

    Border CloseButton()
    {
        var b = new Border
        {
            Background = Brushes.Transparent, CornerRadius = new(6), Cursor = Cursors.Hand, ToolTip = "Leave this tile empty (Esc)",
            Child = new TextBlock { Text = "\uE711", FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12, Foreground = Theme.Muted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        AutomationProperties.SetName(b, "Leave this tile empty");
        b.MouseEnter += (_, _) => b.Background = Theme.CardHover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, _) => Dismissed?.Invoke();
        return b;
    }

    bool AddThumbnail(nint hwnd, Rect room)
    {
        if (Win32.DwmRegisterThumbnail(Handle, hwnd, out nint id) != 0) return false;
        _thumbnails.Add(id);
        if (Win32.DwmQueryThumbnailSourceSize(id, out var size) != 0 || size.X <= 0 || size.Y <= 0) return false;
        double fit = Math.Min(room.Width / size.X, room.Height / size.Y);
        double w = size.X * fit, h = size.Y * fit, x = room.X + (room.Width - w) / 2, y = room.Y + (room.Height - h) / 2;
        var props = new Win32.ThumbnailProps
        {
            Flags = 1 | 4 | 8, // destination, opacity, visible
            Destination = new((int)(x * Scale), (int)(y * Scale), (int)((x + w) * Scale), (int)((y + h) * Scale)),
            Opacity = 255, Visible = true,
        };
        return Win32.DwmUpdateThumbnailProperties(id, ref props) == 0;
    }

    public void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        IsHitTestVisible = false;
        this.To(FadeProperty, 0, 140, done: () =>
        {
            foreach (var id in _thumbnails) Win32.DwmUnregisterThumbnail(id);
            Close();
        });
    }
}
