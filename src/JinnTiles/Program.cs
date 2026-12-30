using System.Windows;
using JinnTiles.Core;

namespace JinnTiles;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 2) return Configure(args[0], args[1]);
        if (!args.Contains(Startup.FromTask) && Startup.StartThroughTask()) return 0;

        using var single = new Mutex(true, "JinnTiles.SingleInstance", out bool first);
        if (!first) return 0;

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Controller? controller = null;
        app.Startup += (_, _) => controller = new Controller(Settings.Load());
        app.Exit += (_, _) => controller?.Dispose();
        return app.Run();
    }

    /// <summary>Used by the installer: the task needs administrator rights, the Run key needs the right user.</summary>
    static int Configure(string what, string value)
    {
        try
        {
            switch (what, value)
            {
                case ("--run-key", "on" or "off"): Startup.SetRunKey(value == "on"); return 0;
                case ("--task", "on" or "off"): Startup.InstallTask(atSignIn: value == "on"); return 0;
                case ("--task", "remove"): Startup.RemoveTask(); return 0;
                default: return 2;
            }
        }
        catch (Exception e) when (Startup.IsTaskError(e)) { return 1; }
    }
}
