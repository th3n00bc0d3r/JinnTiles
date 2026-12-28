using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using JinnTiles.Core;
using JinnTiles.Native;

namespace JinnTiles.UI;

/// <summary>Click-through overlay that shows, at full size, where the window will land.</summary>
internal sealed class PreviewWindow() : FloatingWindow(extraExStyle: Win32.WS_EX_TRANSPARENT)
{
    readonly Canvas _canvas = new() { Opacity = 0 };
    readonly Canvas _others = new();
    readonly Border _active = new() { Background = Theme.EmberGlass, BorderBrush = Theme.Ember, BorderThickness = new(2), CornerRadius = new(10) };
    readonly Image _icon = new() { Width = 48, Height = 48 };
    static readonly Brush OtherFill = new SolidColorBrush(Color.FromArgb(0x59, 0x17, 0x19, 0x20));
    static readonly Brush OtherLine = new SolidColorBrush(Color.FromArgb(0x73, 0xFF, 0xFF, 0xFF));

    bool _shown;
    Target? _target;

    public void Show(Target target, Display display, int gap, nint hwnd)
    {
        if (_shown && _target == target) return;
        if (Content == null)
        {
            _active.Child = _icon;
            _canvas.Children.Add(_others);
            _canvas.Children.Add(_active);
            Content = _canvas;
        }
        if (!_shown)
        {
            Place(display.Work, display.Scale);
            if (!IsVisible) Show();
            _icon.Source = WindowCatalog.Icon(hwnd);
            _canvas.To(OpacityProperty, 1, 160);
        }

        Rect Local(int zone)
        {
            var r = target.Layout.Zones[zone].Resolve(display.Work, gap);
            return new(ToLocal(new(r.Left, r.Top)), ToLocal(new(r.Right, r.Bottom)));
        }

        _others.Children.Clear();
        for (int i = 0; i < target.Layout.Zones.Count; i++)
        {
            if (i == target.Zone) continue;
            var r = Local(i);
            _others.Children.Add(new Border { Background = OtherFill, BorderBrush = OtherLine, BorderThickness = new(1), CornerRadius = new(10) }.At(r.X, r.Y, r.Width, r.Height));
        }

        // The highlight slides from tile to tile, and grows out of the first one.
        var to = Local(target.Zone);
        double inset = Math.Min(to.Width, to.Height) * .06;
        double? From(double v) => _shown ? null : v;
        _active.To(Canvas.LeftProperty, to.X, 240, from: From(to.X + inset));
        _active.To(Canvas.TopProperty, to.Y, 240, from: From(to.Y + inset));
        _active.To(WidthProperty, to.Width, 240, from: From(to.Width - 2 * inset));
        _active.To(HeightProperty, to.Height, 240, from: From(to.Height - 2 * inset));
        _shown = true;
        _target = target;
    }

    public void Dismiss()
    {
        if (!_shown) return;
        _shown = false;
        _target = null;
        _canvas.To(OpacityProperty, 0, 160, done: () => { if (!_shown) Hide(); });
    }
}
