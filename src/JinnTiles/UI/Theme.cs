using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace JinnTiles.UI;

/// <summary>Colours and small element helpers. The accent is ember: in folklore, jinn are made of smokeless fire.</summary>
internal static class Theme
{
    public static readonly Color EmberColor = Color.FromRgb(0xFF, 0x7A, 0x33);
    public static readonly Color FlameColor = Color.FromRgb(0xFF, 0xC0, 0x6A);
    public static readonly Brush Ember = Freeze(new LinearGradientBrush(FlameColor, EmberColor, 60));
    public static readonly Brush EmberGlass = Freeze(new LinearGradientBrush(WithAlpha(FlameColor, 0x70), WithAlpha(EmberColor, 0x70), 60));
    public static readonly Brush Panel = Solid(0xF5, 0x17, 0x19, 0x20);
    public static readonly Brush PanelOpaque = Solid(0xFF, 0x17, 0x19, 0x20);
    public static readonly Brush Card = Solid(0xFF, 0x22, 0x25, 0x2E);
    public static readonly Brush CardHover = Solid(0xFF, 0x30, 0x34, 0x40);
    public static readonly Brush Tile = Solid(0xFF, 0x4A, 0x50, 0x60);
    public static readonly Brush Line = Solid(0x26, 0xFF, 0xFF, 0xFF);
    public static readonly Brush Text = Solid(0xFF, 0xF2, 0xF3, 0xF6);
    public static readonly Brush Muted = Solid(0xFF, 0xA6, 0xAC, 0xBA);
    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");

    static Brush Solid(byte a, byte r, byte g, byte b) => Freeze(new SolidColorBrush(Color.FromArgb(a, r, g, b)));
    static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    static Brush Freeze(Brush b) { b.Freeze(); return b; }

    public static TextBlock Label(string text, double size, Brush brush, bool strong = false) => new()
    {
        Text = text, FontFamily = Font, FontSize = size, Foreground = brush,
        FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
    };

    public static DropShadowEffect Shadow(double blur, double opacity) =>
        new() { BlurRadius = blur, ShadowDepth = 3, Direction = 270, Opacity = opacity, Color = Colors.Black };

    public static T At<T>(this T e, double x, double y, double w, double h) where T : FrameworkElement
    {
        Canvas.SetLeft(e, x); Canvas.SetTop(e, y);
        e.Width = Math.Max(0, w); e.Height = Math.Max(0, h);
        return e;
    }
}

internal static class Motion
{
    public static readonly IEasingFunction Out = new QuinticEase { EasingMode = EasingMode.EaseOut };
    public static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 };

    /// <summary>Animates from the current value, or jumps when the user has turned Windows animations off.</summary>
    public static void To<T>(this T target, DependencyProperty property, double value, double ms = 180,
        IEasingFunction? ease = null, double delay = 0, double? from = null, Action? done = null) where T : IAnimatable
    {
        bool animate = SystemParameters.ClientAreaAnimation;
        var a = new DoubleAnimation(value, TimeSpan.FromMilliseconds(animate ? ms : 0))
        {
            EasingFunction = ease ?? Out,
            BeginTime = TimeSpan.FromMilliseconds(animate ? delay : 0),
        };
        if (from is { } f)
        {
            // Hold the start value through the delay, or the element would flash at its old one.
            if (target is DependencyObject o && delay > 0) { target.BeginAnimation(property, null); o.SetValue(property, f); }
            a.From = f;
        }
        if (done != null) a.Completed += (_, _) => done();
        target.BeginAnimation(property, a);
    }

    public static void ScaleTo(this ScaleTransform s, double value, double ms = 180, IEasingFunction? ease = null, double delay = 0, double? from = null)
    {
        s.To(ScaleTransform.ScaleXProperty, value, ms, ease, delay, from);
        s.To(ScaleTransform.ScaleYProperty, value, ms, ease, delay, from);
    }
}
