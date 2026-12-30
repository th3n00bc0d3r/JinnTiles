using JinnTiles.Core;
using JinnTiles.Native;

namespace JinnTiles.Tests;

public class LayoutTests
{
    // Odd sizes and a negative origin, as on a monitor left of the primary one.
    static readonly PxRect Work = new(-1367, 13, 0, 1064);

    public static TheoryData<string, int> Cases()
    {
        var data = new TheoryData<string, int>();
        foreach (var l in Layout.Presets()) foreach (int gap in (int[])[0, 7, 8, 16]) data.Add(l.Name, gap);
        return data;
    }

    [Theory, MemberData(nameof(Cases))]
    public void Tiles_stay_on_screen_and_are_separated_by_the_gap(string name, int gap)
    {
        var rects = Layout.Presets().Single(l => l.Name == name).Zones.Select(z => z.Resolve(Work, gap)).ToList();
        Assert.Equal(Work.Left + gap, rects.Min(r => r.Left));
        Assert.Equal(Work.Top + gap, rects.Min(r => r.Top));
        Assert.Equal(Work.Right - gap, rects.Max(r => r.Right));
        Assert.Equal(Work.Bottom - gap, rects.Max(r => r.Bottom));
        for (int i = 0; i < rects.Count; i++)
            for (int j = i + 1; j < rects.Count; j++)
            {
                var (a, b) = (rects[i], rects[j]);
                int dx = Math.Max(b.Left - a.Right, a.Left - b.Right), dy = Math.Max(b.Top - a.Bottom, a.Top - b.Bottom);
                Assert.True(Math.Max(dx, dy) >= gap, $"{a} and {b} are too close");
            }
    }

    [Fact]
    public void Halves_meet_exactly_without_a_gap()
    {
        var zones = Layout.Presets()[0].Zones;
        Assert.Equal(zones[0].Resolve(Work, 0).Right, zones[1].Resolve(Work, 0).Left);
    }

    [Fact]
    public void Every_point_in_a_preset_belongs_to_a_tile()
    {
        foreach (var l in Layout.Presets())
            for (double x = 0; x < .9999; x += .0101)
                for (double y = 0; y < .9999; y += .0101)
                    Assert.True(l.ZoneAt(x, y) >= 0, $"{l.Name} at {x}, {y}");
    }

    [Fact]
    public void Broken_layouts_are_dropped_and_good_ones_kept()
    {
        var s = Settings.Parse("""
            { "Gap": 999, "IconY": -4, "Layouts": [
              null,
              { "Name": "Off screen", "Zones": [ { "X": 0.8, "Y": 0, "W": 0.5, "H": 1 } ] },
              { "Name": "Null tile", "Zones": [ null ] },
              { "Name": "No tiles" },
              { "Name": "Mine", "Zones": [ { "X": 0, "Y": 0, "W": 0.25, "H": 1 }, { "X": 0.25, "Y": 0, "W": 0.75, "H": 1 } ] },
            ] }
            """);
        Assert.Equal("Mine", Assert.Single(s.Layouts).Name);
        Assert.Equal(64, s.Gap);
        Assert.Equal(0, s.IconY);
    }

    [Fact]
    public void Icons_keep_their_own_place_and_other_monitors_use_the_default()
    {
        var s = Settings.Parse("""{ "IconX": 0.9, "IconY": 0.8, "Icons": { "A": { "X": 0.1, "Y": 7 }, "B": null } }""");
        Assert.Equal(new IconSpot(.1, 1), s.IconOn("A"));
        Assert.Equal(new IconSpot(.9, .8), s.IconOn("B"));
        s.ResetIcons();
        Assert.Equal(new IconSpot(1, .5), s.IconOn("A"));
    }

    [Theory, InlineData(true), InlineData(false)]
    public void Startup_task_is_read_back_only_by_the_copy_it_starts(bool atSignIn)
    {
        const string exe = @"C:\Program Files\Tom & Co\JinnTiles.exe";
        string xml = Startup.TaskXml(exe, atSignIn);
        Assert.Equal(atSignIn, Startup.ReadTaskXml(xml, exe.ToUpperInvariant()));
        Assert.Null(Startup.ReadTaskXml(xml, @"C:\Downloads\JinnTiles.exe"));
    }

    [Fact]
    public void Presets_return_when_no_layout_is_usable() =>
        Assert.Equal(Layout.Presets().Count, Settings.Parse("""{ "Layouts": [] }""").Layouts.Count);
}
