using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using JinnTiles.Native;

namespace JinnTiles.Core;

/// <summary>Glides other applications' windows into place.</summary>
internal static class WindowTiler
{
    const double DurationMs = 240;
    const uint Flags = Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_NOOWNERZORDER;

    /// <returns>False if Windows would not let us move it, for example because it runs as administrator.</returns>
    public static async Task<bool> MoveAsync(nint hwnd, PxRect target)
    {
        if (!Win32.IsWindow(hwnd) || Win32.IsHungAppWindow(hwnd)) return false;
        if (Win32.IsZoomed(hwnd) || Win32.IsIconic(hwnd)) Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
        if (!Win32.SetWindowPos(hwnd, 0, 0, 0, 0, 0, Flags | Win32.SWP_NOMOVE | Win32.SWP_NOSIZE)) return false;

        Win32.GetWindowRect(hwnd, out var from);
        if (SystemParameters.ClientAreaAnimation) await Glide(hwnd, from, WithBorders(hwnd, target));
        Set(hwnd, WithBorders(hwnd, target));

        // Crossing to a monitor with another scale changes the invisible borders, so check once more.
        await Task.Delay(60);
        if (Win32.VisibleFrame(hwnd) != target) Set(hwnd, WithBorders(hwnd, target));
        return Win32.IsWindow(hwnd);
    }

    static Task Glide(nint hwnd, PxRect from, PxRect to)
    {
        var done = new TaskCompletionSource();
        var clock = Stopwatch.StartNew();
        PxRect? posted = null;

        void Frame(object? s, EventArgs e)
        {
            double t = clock.Elapsed.TotalMilliseconds / DurationMs;
            if (t >= 1 || !Win32.IsWindow(hwnd))
            {
                CompositionTarget.Rendering -= Frame;
                done.SetResult();
                return;
            }
            // Skip frames a slow app has not caught up with; queued moves would play back late.
            Win32.GetWindowRect(hwnd, out var now);
            if (posted is { } p && (now.Left != p.Left || now.Top != p.Top)) return;

            var r = PxRect.Lerp(from, to, 1 - Math.Pow(1 - t, 4));
            Set(hwnd, r, Win32.SWP_ASYNCWINDOWPOS);
            posted = r;
        }

        CompositionTarget.Rendering += Frame;
        return done.Task;
    }

    static void Set(nint hwnd, PxRect r, uint extra = 0) =>
        Win32.SetWindowPos(hwnd, 0, r.Left, r.Top, r.Width, r.Height, Flags | extra);

    /// <summary>Grows the target by the invisible resize borders so the visible frame lands exactly on it.</summary>
    static PxRect WithBorders(nint hwnd, PxRect t)
    {
        Win32.GetWindowRect(hwnd, out var full);
        var seen = Win32.VisibleFrame(hwnd);
        int Border(int px) => px is >= 0 and <= 40 ? px : 0;
        return new(
            t.Left - Border(seen.Left - full.Left), t.Top - Border(seen.Top - full.Top),
            t.Right + Border(full.Right - seen.Right), t.Bottom + Border(full.Bottom - seen.Bottom));
    }
}
