using System.Diagnostics;
using System.IO;
using JinnTiles.Core;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace JinnTiles.UI;

/// <summary>The tray icon and the menu it shares with the floating icon.</summary>
internal sealed class Menu : IDisposable
{
    readonly Forms.NotifyIcon _tray;
    readonly Forms.ContextMenuStrip _menu = new() { Renderer = new DarkRenderer(), ForeColor = Drawing.Color.FromArgb(0xF2, 0xF3, 0xF6), ShowImageMargin = false, ShowCheckMargin = true };

    public event Action? ResetIcon;
    public event Action? Quit;

    public Menu(Settings settings)
    {
        using var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/JinnTiles;component/Assets/jinn-tiles.ico")).Stream;
        _tray = new() { Icon = new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize), Text = "Jinn Tiles", ContextMenuStrip = _menu, Visible = true };

        Forms.ToolStripMenuItem Item(string text, Action click)
        {
            var item = new Forms.ToolStripMenuItem(text) { ForeColor = _menu.ForeColor, Padding = new(0, 3, 0, 3) };
            item.Click += (_, _) => click();
            _menu.Items.Add(item);
            return item;
        }

        (Forms.ToolStripMenuItem Item, int Gap)[] gaps =
            [.. new[] { ("No gaps", 0), ("Small gaps", 8), ("Large gaps", 16) }.Select(g => (Item(g.Item1, () => { settings.Gap = g.Item2; settings.Save(); }), g.Item2))];
        _menu.Items.Add(new Forms.ToolStripSeparator());
        var suggest = Item("Suggest windows for empty tiles", () => { settings.SuggestWindows = !settings.SuggestWindows; settings.Save(); });
        var startup = Item("Start with Windows", ToggleStartup);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        Item("Edit layouts", () =>
        {
            settings.Save();
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe")) { ArgumentList = { Settings.FilePath } });
        });
        Item("Move icons to centre right", () => ResetIcon?.Invoke());
        Item("Quit Jinn Tiles", () => Quit?.Invoke());

        _menu.Opening += (_, _) =>
        {
            foreach (var (item, gap) in gaps) item.Checked = settings.Gap == gap;
            suggest.Checked = settings.SuggestWindows;
            startup.Checked = Startup.Enabled;
        };
    }

    static void ToggleStartup()
    {
        try { Startup.Enabled = !Startup.Enabled; }
        catch (Exception e) when (Startup.IsTaskError(e))
        {
            Forms.MessageBox.Show("Changing this needs an administrator account.", "Jinn Tiles", Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Information);
        }
    }

    public void ShowAtCursor() => _menu.Show(Forms.Cursor.Position);

    public void Dispose() { _tray.Visible = false; _tray.Dispose(); _menu.Dispose(); }

    sealed class DarkRenderer() : Forms.ToolStripProfessionalRenderer(new Colors())
    {
        protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            using var pen = new Drawing.Pen(Drawing.Color.FromArgb(0xFF, 0x9A, 0x4D), 2);
            e.Graphics.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.DrawLines(pen, [new Drawing.PointF(r.X + r.Width * .2f, r.Y + r.Height * .52f), new(r.X + r.Width * .42f, r.Y + r.Height * .74f), new(r.X + r.Width * .8f, r.Y + r.Height * .28f)]);
        }
    }

    sealed class Colors : Forms.ProfessionalColorTable
    {
        static readonly Drawing.Color Back = Drawing.Color.FromArgb(0x17, 0x19, 0x20), Hover = Drawing.Color.FromArgb(0x30, 0x34, 0x40);
        public override Drawing.Color ToolStripDropDownBackground => Back;
        public override Drawing.Color ImageMarginGradientBegin => Back;
        public override Drawing.Color ImageMarginGradientMiddle => Back;
        public override Drawing.Color ImageMarginGradientEnd => Back;
        public override Drawing.Color MenuBorder => Hover;
        public override Drawing.Color MenuItemBorder => Hover;
        public override Drawing.Color MenuItemSelected => Hover;
        public override Drawing.Color MenuItemSelectedGradientBegin => Hover;
        public override Drawing.Color MenuItemSelectedGradientEnd => Hover;
        public override Drawing.Color SeparatorDark => Hover;
        public override Drawing.Color SeparatorLight => Back;
    }
}
