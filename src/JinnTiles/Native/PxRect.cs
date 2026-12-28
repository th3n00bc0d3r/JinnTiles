using System.Runtime.InteropServices;

namespace JinnTiles.Native;

/// <summary>A rectangle in physical screen pixels. Same memory layout as the Win32 RECT.</summary>
[StructLayout(LayoutKind.Sequential)]
public record struct PxRect(int Left, int Top, int Right, int Bottom)
{
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;

    public readonly bool Contains(PxPoint p, int inflate = 0) =>
        p.X >= Left - inflate && p.X < Right + inflate && p.Y >= Top - inflate && p.Y < Bottom + inflate;

    public static PxRect Lerp(PxRect a, PxRect b, double t)
    {
        int L(int from, int to) => (int)Math.Round(from + (to - from) * t);
        return new(L(a.Left, b.Left), L(a.Top, b.Top), L(a.Right, b.Right), L(a.Bottom, b.Bottom));
    }
}

[StructLayout(LayoutKind.Sequential)]
public record struct PxPoint(int X, int Y);
