using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using JinnTiles.Core;
using JinnTiles.Native;

namespace JinnTiles.UI;

/// <summary>The small floating icon. Drag it anywhere, click it, or drop a window on it.</summary>
internal sealed class OrbWindow : FloatingWindow
{
    const double Size = 120, Diameter = 48, Margin_ = 14, ReachDistance = 280;

    readonly Settings _settings;
    readonly ScaleTransform _scale = new(1, 1);
    readonly TranslateTransform _shake = new();
    readonly Grid _orb;
    readonly Ellipse _heat, _ring;
    readonly ScaleTransform _ringScale = new(1, 1);
    readonly (TranslateTransform Move, Vector Direction)[] _tiles;

    PxPoint _center, _pressCursor, _pressCenter;
    bool _pressed, _moving;
    double _nearness;

    public event Action? Clicked;
    public event Action? MenuRequested;
    public event Action? MoveStarted;

    public Display Display { get; private set; }
    public PxPoint Center => _center;

    public OrbWindow(Settings settings)
    {
        _settings = settings;
        Rectangle Tile(double w, double h, Brush fill, double x, double y, Vector direction, out (TranslateTransform, Vector) entry)
        {
            var move = new TranslateTransform();
            entry = (move, direction);
            return new Rectangle { RadiusX = 2.5, RadiusY = 2.5, Fill = fill, RenderTransform = move }.At(x, y, w, h);
        }
        var glyph = new Canvas { Width = 22, Height = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _tiles = new (TranslateTransform, Vector)[3];
        glyph.Children.Add(Tile(10, 22, Theme.Ember, 0, 0, new(-1, 0), out _tiles[0]));
        glyph.Children.Add(Tile(10, 10, Theme.Text, 12, 0, new(1, -1), out _tiles[1]));
        glyph.Children.Add(Tile(10, 10, Theme.Muted, 12, 12, new(1, 1), out _tiles[2]));

        _heat = new Ellipse
        {
            Opacity = 0, IsHitTestVisible = false,
            Fill = new RadialGradientBrush(Color.FromArgb(0x90, 0xFF, 0x7A, 0x33), Color.FromArgb(0, 0xFF, 0x7A, 0x33)),
            Margin = new Thickness(-20),
        };
        _ring = new Ellipse { Stroke = Theme.Ember, StrokeThickness = 2, Opacity = 0, IsHitTestVisible = false, RenderTransform = _ringScale, RenderTransformOrigin = new(.5, .5) };
        var face = new Ellipse { Fill = Theme.Panel, Stroke = Theme.Line, StrokeThickness = 1, Effect = Theme.Shadow(12, .45) };
        _orb = new Grid
        {
            Width = Diameter, Height = Diameter, RenderTransformOrigin = new(.5, .5), Opacity = .9,
            RenderTransform = new TransformGroup { Children = { _scale, _shake } },
            Children = { _heat, _ring, face, glyph },
        };
        Content = new Grid { Children = { _orb } };

        _orb.Cursor = Cursors.Hand;
        _orb.ToolTip = "Drop a window here to tile it. Drag to move this icon.";
        ToolTipService.SetInitialShowDelay(_orb, 900);
        System.Windows.Automation.AutomationProperties.SetName(this, "Jinn Tiles");
        _orb.MouseEnter += (_, _) => { if (_nearness == 0) { _scale.ScaleTo(1.1); _orb.To(OpacityProperty, 1); Spread(.5); } };
        _orb.MouseLeave += (_, _) => { if (_nearness == 0) Rest(); };
        _orb.MouseLeftButtonDown += Press;
        _orb.MouseMove += (_, _) => MoveWithCursor();
        _orb.MouseLeftButtonUp += (_, _) => Release();
        _orb.LostMouseCapture += (_, _) => { if (_moving) FinishMove(); _pressed = false; };
        _orb.MouseRightButtonUp += (_, _) => MenuRequested?.Invoke();

        Display = null!;
        Restore();
    }

    public bool Hit(PxPoint p, double slack = 1.35) => Distance(p) <= Diameter / 2 * slack;

    double Distance(PxPoint p) => Math.Sqrt(Math.Pow(p.X - _center.X, 2) + Math.Pow(p.Y - _center.Y, 2)) / Scale;

    /// <summary>Warms up as a dragged window gets closer. Null returns to rest.</summary>
    public void Approach(PxPoint? cursor)
    {
        double n = cursor is { } c ? Math.Clamp(1 - Distance(c) / ReachDistance, 0, 1) : 0;
        if (cursor != null) n = Math.Max(n, 0.08); // A drag anywhere wakes the icon slightly.
        if (Math.Abs(n - _nearness) < 0.02 && n != 0 || n == _nearness) return;
        _nearness = n;
        if (n == 0) { Rest(); return; }
        _scale.ScaleTo(1 + .3 * n, 140);
        _heat.To(OpacityProperty, n, 140);
        _orb.To(OpacityProperty, 1, 140);
        Spread(n);
    }

    void Rest()
    {
        _scale.ScaleTo(1, 320, Motion.Spring);
        _heat.To(OpacityProperty, 0, 240);
        _orb.To(OpacityProperty, .9, 240);
        Spread(0);
    }

    void Spread(double amount)
    {
        foreach (var (move, direction) in _tiles)
        {
            move.To(TranslateTransform.XProperty, direction.X * 2.5 * amount, 200, Motion.Spring);
            move.To(TranslateTransform.YProperty, direction.Y * 2.5 * amount, 200, Motion.Spring);
        }
    }

    /// <summary>One ring outward: the window landed.</summary>
    public void Pulse()
    {
        _ringScale.ScaleTo(1.8, 520, from: 1);
        _ring.To(OpacityProperty, 0, 520, from: .9);
    }

    /// <summary>A short head-shake: this window cannot be tiled.</summary>
    public void Refuse()
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var shake = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames();
        double[] offsets = [-6, 6, -4, 4, -2, 0];
        for (int i = 0; i < offsets.Length; i++)
            shake.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(offsets[i], TimeSpan.FromMilliseconds(60 * (i + 1))));
        _shake.BeginAnimation(TranslateTransform.XProperty, shake);
    }

    /// <summary>Puts the icon where the settings say, for example after the monitors change.</summary>
    public void Restore()
    {
        var all = Display.All();
        var d = all.FirstOrDefault(m => m.Name == _settings.IconMonitor) ?? all.FirstOrDefault(m => m.IsPrimary) ?? Display.At(default);
        MoveCenter(new((int)(d.Work.Left + d.Work.Width * _settings.IconX), (int)(d.Work.Top + d.Work.Height * _settings.IconY)), d);
    }

    void MoveCenter(PxPoint p, Display d)
    {
        Display = d;
        int keep = (int)((Diameter / 2 + Margin_) * d.Scale), half = (int)(Size / 2 * d.Scale);
        _center = new(Math.Clamp(p.X, d.Work.Left + keep, d.Work.Right - keep), Math.Clamp(p.Y, d.Work.Top + keep, d.Work.Bottom - keep));
        Place(new(_center.X - half, _center.Y - half, _center.X + half, _center.Y + half), d.Scale);
    }

    void Press(object sender, MouseButtonEventArgs e)
    {
        _pressed = true;
        _moving = false;
        _pressCursor = Win32.Cursor();
        _pressCenter = _center;
        _orb.CaptureMouse();
        _scale.ScaleTo(.94, 100);
    }

    void MoveWithCursor()
    {
        if (!_pressed) return;
        var c = Win32.Cursor();
        int dx = c.X - _pressCursor.X, dy = c.Y - _pressCursor.Y;
        if (!_moving)
        {
            if (Math.Abs(dx) + Math.Abs(dy) < 5 * Scale) return;
            _moving = true;
            MoveStarted?.Invoke();
            _scale.ScaleTo(1.12, 200, Motion.Spring);
        }
        MoveCenter(new(_pressCenter.X + dx, _pressCenter.Y + dy), Display.At(c));
    }

    void Release()
    {
        bool click = _pressed && !_moving;
        _orb.ReleaseMouseCapture(); // Finishes a move through LostMouseCapture.
        if (click) { _scale.ScaleTo(1.1, 260, Motion.Spring); Clicked?.Invoke(); }
    }

    void FinishMove()
    {
        _moving = false;
        _scale.ScaleTo(1, 320, Motion.Spring);
        var w = Display.Work;
        _settings.IconMonitor = Display.Name;
        _settings.IconX = (_center.X - w.Left) / (double)w.Width;
        _settings.IconY = (_center.Y - w.Top) / (double)w.Height;
        _settings.Save();
    }
}
