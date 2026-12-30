using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace JinnTiles.Core;

/// <summary>Icon centre as fractions of a work area.</summary>
public sealed record IconSpot(double X, double Y);

/// <summary>User preferences, kept as readable JSON so layouts can be edited by hand.</summary>
public sealed class Settings
{
    public const int MaxLayouts = 8;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "JinnTiles";
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JinnTiles", "settings.json");

    /// <summary>Space around tiles, in device-independent pixels.</summary>
    public int Gap { get; set; } = 8;
    /// <summary>Offer open windows for the tiles that are still empty.</summary>
    public bool SuggestWindows { get; set; } = true;
    /// <summary>Where the icon was moved to on each monitor, by monitor name.</summary>
    public Dictionary<string, IconSpot> Icons { get; set; } = [];
    /// <summary>Icon centre on monitors not in <see cref="Icons"/>. The default is centre right.</summary>
    public double IconX { get; set; } = 1;
    public double IconY { get; set; } = 0.5;
    public List<Layout> Layouts { get; set; } = Layout.Presets();

    public static Settings Load()
    {
        if (!File.Exists(FilePath)) return new();
        try { return Parse(File.ReadAllText(FilePath)); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Keep the user's broken file: the next save would otherwise overwrite their layouts.
            try { File.Copy(FilePath, FilePath + ".invalid", overwrite: true); } catch (Exception) { }
            return new();
        }
    }

    internal static Settings Parse(string json)
    {
        var s = JsonSerializer.Deserialize<Settings>(json, Json) ?? new();
        s.Gap = Math.Clamp(s.Gap, 0, 64);
        s.IconX = Math.Clamp(s.IconX, 0, 1);
        s.IconY = Math.Clamp(s.IconY, 0, 1);
        s.Icons = (s.Icons ?? []).Where(i => i.Value != null)
            .ToDictionary(i => i.Key, i => new IconSpot(Math.Clamp(i.Value.X, 0, 1), Math.Clamp(i.Value.Y, 0, 1)));
        s.Layouts = (s.Layouts ?? []).Where(l => l is { IsValid: true }).Take(MaxLayouts).ToList();
        if (s.Layouts.Count == 0) s.Layouts = Layout.Presets();
        return s;
    }

    public IconSpot IconOn(string monitor) => Icons.GetValueOrDefault(monitor) ?? new(IconX, IconY);

    public void ResetIcons()
    {
        Icons.Clear();
        (IconX, IconY) = (1, .5);
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Settings then last for this run only. */ }
    }

    public static bool StartWithWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(RunName) != null; }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue(RunName, $"\"{Environment.ProcessPath}\"");
            else k.DeleteValue(RunName, throwOnMissingValue: false);
        }
    }
}
