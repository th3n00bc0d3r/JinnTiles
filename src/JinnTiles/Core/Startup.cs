using System.IO;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Microsoft.Win32;

namespace JinnTiles.Core;

/// <summary>
/// Starting with Windows, and starting as administrator. A plain copy uses the user's Run key. The
/// installer can add a scheduled task instead, because only a task can start an app elevated without a
/// prompt. While that task exists it is how the app always starts, and its trigger is the on/off switch.
/// </summary>
internal static class Startup
{
    /// <summary>Passed by the task, so that the copy it starts does not ask the task to start another.</summary>
    public const string FromTask = "--from-task";
    const string TaskName = "JinnTiles", RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "JinnTiles";
    static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    static string Exe => Environment.ProcessPath!;

    public static bool Enabled
    {
        get
        {
            if (ReadTask(Exe) is { } atSignIn) return atSignIn;
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(RunName) != null;
        }
        set
        {
            if (ReadTask(Exe) == null) { SetRunKey(value); return; }
            InstallTask(value);
            SetRunKey(false);
        }
    }

    public static void SetRunKey(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(RunName, $"\"{Exe}\"");
        else k.DeleteValue(RunName, throwOnMissingValue: false);
    }

    /// <summary>Hands over to the elevated copy. False when this copy should simply run.</summary>
    public static bool StartThroughTask()
    {
        if (Environment.IsPrivilegedProcess || ReadTask(Exe) == null) return false;
        try
        {
            const int UseSessionId = 4;
            using var me = System.Diagnostics.Process.GetCurrentProcess();
            Folder().GetTask(TaskName).RunEx(null, UseSessionId, me.SessionId, "");
            return true;
        }
        catch (Exception e) when (IsTaskError(e)) { return false; }
    }

    public static void InstallTask(bool atSignIn)
    {
        // Anyone able to replace an exe that starts elevated would gain administrator rights.
        string safe = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + Path.DirectorySeparatorChar;
        if (!Exe.StartsWith(safe, StringComparison.OrdinalIgnoreCase)) throw new UnauthorizedAccessException("The task needs a copy in Program Files.");

        const int CreateOrUpdate = 6, LogonGroup = 4;
        // Administrators control the task; users may see and start it.
        Folder().RegisterTask(TaskName, TaskXml(Exe, atSignIn), CreateOrUpdate, null, null, LogonGroup, "D:P(A;;FA;;;BA)(A;;FA;;;SY)(A;;FRFX;;;BU)");
    }

    public static void RemoveTask()
    {
        try { Folder().DeleteTask(TaskName, 0); }
        catch (FileNotFoundException) { }
    }

    public static bool IsTaskError(Exception e) => e is COMException or IOException or UnauthorizedAccessException;

    static dynamic Folder()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
        service.Connect();
        return service.GetFolder("\\");
    }

    static bool? ReadTask(string exe)
    {
        try { return ReadTaskXml((string)Folder().GetTask(TaskName).Xml, exe); }
        catch (Exception e) when (IsTaskError(e)) { return null; }
    }

    /// <summary>Whether the task starts at sign-in, or null if it belongs to another copy of the app.</summary>
    internal static bool? ReadTaskXml(string xml, string exe)
    {
        var task = XDocument.Parse(xml).Root!;
        string? command = task.Descendants(Ns + "Command").FirstOrDefault()?.Value.Trim('"');
        if (!string.Equals(command, exe, StringComparison.OrdinalIgnoreCase)) return null;
        return task.Descendants(Ns + "LogonTrigger").Any(t => (bool?)t.Element(Ns + "Enabled") ?? true);
    }

    /// <summary>Runs for whoever signs in, with the highest rights that user has.</summary>
    internal static string TaskXml(string exe, bool atSignIn) => new XElement(Ns + "Task", new XAttribute("version", "1.3"),
        new XElement(Ns + "RegistrationInfo", new XElement(Ns + "Description", "Starts Jinn Tiles as administrator, so it can tile administrator windows.")),
        new XElement(Ns + "Triggers", new XElement(Ns + "LogonTrigger", new XElement(Ns + "Enabled", atSignIn))),
        new XElement(Ns + "Principals", new XElement(Ns + "Principal", new XAttribute("id", "Author"),
            new XElement(Ns + "GroupId", "S-1-5-32-545"), new XElement(Ns + "RunLevel", "HighestAvailable"))),
        new XElement(Ns + "Settings",
            new XElement(Ns + "MultipleInstancesPolicy", "Parallel"), // One per signed-in user; a mutex stops doubles.
            new XElement(Ns + "DisallowStartIfOnBatteries", false),
            new XElement(Ns + "StopIfGoingOnBatteries", false),
            new XElement(Ns + "ExecutionTimeLimit", "PT0S"),
            new XElement(Ns + "Priority", 4)),
        new XElement(Ns + "Actions", new XAttribute("Context", "Author"),
            new XElement(Ns + "Exec", new XElement(Ns + "Command", exe), new XElement(Ns + "Arguments", FromTask)))).ToString();
}
