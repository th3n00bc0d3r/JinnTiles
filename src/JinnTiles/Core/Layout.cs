using JinnTiles.Native;

namespace JinnTiles.Core;

/// <summary>Part of a screen, as fractions (0 to 1) of the work area.</summary>
public sealed record Zone(double X, double Y, double W, double H)
{
    const double Eps = 0.001;

    public bool IsValid =>
        X >= 0 && Y >= 0 && W > 0.02 && H > 0.02 && X + W <= 1 + Eps && Y + H <= 1 + Eps;

    public bool Contains(double x, double y) => x >= X && x < X + W && y >= Y && y < Y + H;

    /// <summary>
    /// Pixel rectangle inside <paramref name="work"/>. Screen edges get a full gap and shared
    /// edges split one, so every space between and around tiles is the same width.
    /// </summary>
    public PxRect Resolve(PxRect work, int gap)
    {
        int near = gap - gap / 2, far = gap / 2;
        int Edge(int origin, int size, double f) => origin + (int)Math.Round(size * f);
        return new(
            Edge(work.Left, work.Width, X) + (X < Eps ? gap : near),
            Edge(work.Top, work.Height, Y) + (Y < Eps ? gap : near),
            Edge(work.Left, work.Width, X + W) - (X + W > 1 - Eps ? gap : far),
            Edge(work.Top, work.Height, Y + H) - (Y + H > 1 - Eps ? gap : far));
    }
}

public sealed record Layout(string Name, List<Zone> Zones)
{
    public static List<Layout> Presets() =>
    [
        new("Halves", [new(0, 0, .5, 1), new(.5, 0, .5, 1)]),
        new("Stacked", [new(0, 0, 1, .5), new(0, .5, 1, .5)]),
        new("Wide left", [new(0, 0, 2 / 3d, 1), new(2 / 3d, 0, 1 / 3d, 1)]),
        new("Wide right", [new(0, 0, 1 / 3d, 1), new(1 / 3d, 0, 2 / 3d, 1)]),
        new("Thirds", [new(0, 0, 1 / 3d, 1), new(1 / 3d, 0, 1 / 3d, 1), new(2 / 3d, 0, 1 / 3d, 1)]),
        new("Main and two", [new(0, 0, .6, 1), new(.6, 0, .4, .5), new(.6, .5, .4, .5)]),
        new("Quarters", [new(0, 0, .5, .5), new(.5, 0, .5, .5), new(0, .5, .5, .5), new(.5, .5, .5, .5)]),
        new("Full", [new(0, 0, 1, 1)]),
    ];

    public bool IsValid => !string.IsNullOrWhiteSpace(Name) && Zones is { Count: > 0 } && Zones.All(z => z is { IsValid: true });

    /// <summary>The zone under a point given as fractions, or -1.</summary>
    public int ZoneAt(double x, double y) => Zones.FindIndex(z => z.Contains(x, y));
}
