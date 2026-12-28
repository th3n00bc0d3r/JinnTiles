using System.Windows;
using JinnTiles.Core;

namespace JinnTiles;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        using var single = new Mutex(true, "JinnTiles.SingleInstance", out bool first);
        if (!first) return;

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Controller? controller = null;
        app.Startup += (_, _) => controller = new Controller(Settings.Load());
        app.Exit += (_, _) => controller?.Dispose();
        app.Run();
    }
}
