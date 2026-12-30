# Jinn Tiles

A small, open source window tiler for Windows. A floating icon sits at the edge of each screen.
Drag any window onto it, pick a tile, and the window glides into place.

![Pointing at the left half in the layout menu previews it at full size](docs/drop.png)

## Download

Get `JinnTiles-Setup.exe` from the [latest release](https://github.com/th3n00bc0d3r/JinnTiles/releases/latest)
and run it. It installs for everyone on the PC, adds a Start menu entry and can be removed from Windows
Settings. To update, run the newer setup. It needs 64-bit Windows 10 or 11.

Setup can also make Jinn Tiles **run as administrator**, without a prompt each time. Choose this if you
want to tile windows that run as administrator, such as an admin terminal. It is off by default, because
it gives the app more rights than it needs for ordinary windows.

To use it without installing, get `JinnTiles.exe` from the same page instead.

The files are not code signed, so Windows SmartScreen may warn you the first time. If you trust it, choose
**More info**, then **Run anyway**, or build it yourself as described below.

## How it works

1. **Drag a window to the icon.** It warms up as you get close, and a menu of layouts opens.
2. **Point at a tile.** A full-size preview shows exactly where the window will land.
3. **Let go.** The window moves there, and the next empty tile offers your other open windows as
   live previews. Click one to fill the tile, or press Esc to leave it empty.

![The window fills the left half and the right half offers other open windows](docs/suggest.png)

*Both pictures are the app's own interface rendered over demo windows. The suggested windows here are
minimized, so they show their icons instead of live previews.*

You can also drop a window on the icon itself, or just click the icon to tile the window you are
using. The menu then stays open until you choose a tile.

Every monitor has its own icon, and windows are tiled on the monitor whose icon you use. Icons come and
go as monitors are connected and removed. Drag an icon to move it anywhere on its monitor.
Right-click an icon (or the tray icon) for gaps, suggestions, starting with Windows, and quitting.

## Build

Needs Windows 10 or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet run --project src/JinnTiles
dotnet test
dotnet publish src/JinnTiles -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
```

The last command makes the portable exe, which includes .NET. Use `--self-contained false` and drop the
two options after `PublishSingleFile` for a small exe that needs the .NET 10 Desktop Runtime.

The installer is made with [Inno Setup 6](https://jrsoftware.org/isinfo.php), from a plain folder build:

```
dotnet publish src/JinnTiles -c Release -r win-x64 --self-contained true -p:DebugType=none -o publish/app
ISCC installer/JinnTiles.iss
```

## Your own layouts

Choose **Edit layouts** from the menu. Tiles are fractions of the screen, measured from the top left.
Saved changes appear the next time the layout menu opens. Up to 8 layouts are shown.

```json
{ "Name": "Sidebar", "Zones": [
  { "X": 0,    "Y": 0, "W": 0.25, "H": 1 },
  { "X": 0.25, "Y": 0, "W": 0.75, "H": 1 }
] }
```

## Limits

- Windows running as administrator can only be tiled if Jinn Tiles runs as administrator too. Setup has
  an option for that.
- Fixed-size windows are ignored, and some apps will not shrink below their own minimum size.
- Apps that draw and drag their own window without telling Windows do not wake the icon. Click the
  icon to tile those.
- A monitor's icon hides while the app you are using is fullscreen there.

## Code

| Path | What it does |
| --- | --- |
| `Controller.cs` | Connects everything: drag, point, drop, suggest |
| `Core/` | Layout maths, settings, finding and moving windows |
| `UI/` | Icon, layout menu, preview, suggestions, tray menu |
| `Native/` | Win32 and DWM calls, monitors |
| `installer/` | Inno Setup script |

## License

[MIT](LICENSE)
