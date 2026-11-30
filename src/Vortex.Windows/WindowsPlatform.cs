using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Vortex.Core;
using Vortex.Engine;
using Vortex.Recovery;

namespace Vortex.Windows;

public sealed class WindowsPlatform(WindowsInventory inventory, PlaybookCatalog playbooks, CompatibilityCatalog compatibility,
    ChangeJournal journal, ConfigurationStore config, OptimisationEngine engine)
{
    public WindowsInventory Inventory { get; } = inventory;
    public PlaybookCatalog Playbooks { get; } = playbooks;
    public ChangeJournal Journal { get; } = journal;
    public ConfigurationStore Config { get; } = config;
    public OptimisationEngine Engine { get; } = engine;

    public static async Task<WindowsPlatform> OpenAsync(string installation, string state, CancellationToken token = default)
    {
        var playbooks = await PlaybookCatalog.LoadAsync(Path.Combine(installation, "playbooks"), token);
        var compatibility = await CompatibilityCatalog.LoadAsync(Path.Combine(installation, "compatibility"), token);
        var journal = new ChangeJournal(state);
        var handlers = new IOperationHandler[] { new PowerOperation(), new AnimationOperation(), new WallpaperOperation(installation) };
        return new(new WindowsInventory(), playbooks, compatibility, journal, new(state), new(playbooks, journal, handlers));
    }

    public CompatibilityResult Compatible(SystemReport system) =>
        compatibility.Evaluate(system, DateOnly.FromDateTime(DateTime.Today));

    public async Task ExportReportAsync(string path, SystemReport system, CancellationToken token = default)
    {
        var history = await Journal.ReadAsync(token);
        var target = Compatible(system);
        await VortexJson.WriteAsync(path, new
        {
            ApplicationVersion = VortexPaths.Version,
            system.Windows, system.EditionId, system.Build, system.Revision, system.Architecture,
            system.Cpu, system.CpuManufacturer, system.LogicalProcessors, system.RamBytes, system.Gpus,
            Drives = system.Volumes.Select(volume => new { volume.Kind, volume.TotalBytes, volume.FreeBytes }),
            system.Virtualisation, system.Tpm, system.SecureBoot, system.BitLocker, system.PendingRestart,
            Compatibility = target.State,
            Changes = history.Select(item => new { item.Operation, item.Status, item.RestartRequired })
        }, token);
    }
}

public static class DeveloperTools
{
    public static IReadOnlyList<ToolOption> Catalog { get; } =
    [
        new("Visual Studio Code", "code", "Microsoft.VisualStudioCode"),
        new("Git", "git", "Git.Git"),
        new("GitHub CLI", "gh", "GitHub.cli"),
        new("Python 3.14", "python", "Python.Python.3.14"),
        new("Node.js LTS", "node", "OpenJS.NodeJS.LTS"),
        new("Rustup", "rustup", "Rustlang.Rustup"),
        new(".NET 10 SDK", "dotnet", "Microsoft.DotNet.SDK.10"),
        new("Temurin Java 21 JDK", "java", "EclipseAdoptium.Temurin.21.JDK"),
        new("Windows Terminal", "wt", "Microsoft.WindowsTerminal")
    ];

    public static bool IsOnPath(string command)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(directory => File.Exists(Path.Combine(directory.Trim('"'), command + ".exe")) ||
                File.Exists(Path.Combine(directory.Trim('"'), command + ".cmd")));
    }

    public static void Install(string packageId)
    {
        if (!Catalog.Any(tool => tool.PackageId == packageId)) throw new ArgumentException("Unknown tool.");
        var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WindowsApps", "winget.exe");
        if (!File.Exists(winget)) throw new InvalidOperationException("Install Microsoft App Installer to use WinGet.");
        Launch(winget, "install", "--id", packageId, "--exact", "--source", "winget", "--interactive");
    }

    public static void OpenEditor(string directory)
    {
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("Select a project folder.");
        if (!IsOnPath("code")) throw new InvalidOperationException("Visual Studio Code is unavailable on PATH.");
        Launch("code", directory);
    }

    public static void OpenTerminal(string directory)
    {
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("Select a project folder.");
        if (!IsOnPath("wt")) throw new InvalidOperationException("Windows Terminal is unavailable on PATH.");
        Launch("wt.exe", "-d", directory);
    }

    private static void Launch(string executable, params string[] arguments)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        Process.Start(start)?.Dispose();
    }
}

public static class WindowsDesktop
{
    public static bool BusyFullscreen
    {
        get
        {
            if (SHQueryUserNotificationState(out var state) != 0) return true;
            if (state is 1 or 2 or 3 or 4 or 6) return true;
            var foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero || foreground == GetShellWindow()) return false;
            var monitor = MonitorFromWindow(foreground, 2);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            return GetWindowRect(foreground, out var window) && GetMonitorInfo(monitor, ref info) &&
                window.Left <= info.Monitor.Left && window.Top <= info.Monitor.Top &&
                window.Right >= info.Monitor.Right && window.Bottom >= info.Monitor.Bottom;
        }
    }

    public static void ConfigureUpdateTask(bool enabled, string executable)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User?.Value ?? throw new InvalidOperationException("The current user's SID is unavailable.");
        var type = Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!;
        dynamic scheduler = Activator.CreateInstance(type)!;
        try
        {
            scheduler.Connect();
            dynamic folder = scheduler.GetFolder("\\");
            try
            {
                var name = $"VORTEX OS Update Check {user}";
                if (!enabled)
                {
                    try { folder.DeleteTask(name, 0); }
                    catch (COMException ex) when ((uint)ex.HResult is 0x80070002 or 0x8004130F) { }
                    return;
                }
                dynamic definition = scheduler.NewTask(0);
                definition.RegistrationInfo.Description = "Checks official VORTEX OS releases at logon and every six hours.";
                definition.Principal.UserId = user;
                definition.Principal.LogonType = 3; // TASK_LOGON_INTERACTIVE_TOKEN
                definition.Principal.RunLevel = 0;
                definition.Settings.DisallowStartIfOnBatteries = false;
                definition.Settings.StopIfGoingOnBatteries = false;
                definition.Settings.ExecutionTimeLimit = "PT3M";
                definition.Settings.MultipleInstances = 2; // TASK_INSTANCES_IGNORE_NEW
                dynamic logon = definition.Triggers.Create(9);
                logon.UserId = user;
                logon.Delay = "PT2M";
                dynamic periodic = definition.Triggers.Create(1);
                periodic.StartBoundary = DateTimeOffset.Now.AddHours(6).ToString("yyyy-MM-dd'T'HH:mm:sszzz");
                periodic.Repetition.Interval = "PT6H";
                dynamic action = definition.Actions.Create(0);
                action.Path = Path.GetFullPath(executable);
                action.Arguments = "--scheduled-update";
                folder.RegisterTaskDefinition(name, definition, 6, user, null, 3, null);
            }
            finally { Marshal.FinalReleaseComObject(folder); }
        }
        finally { Marshal.FinalReleaseComObject(scheduler); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Monitor, Work; public int Flags; }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out Rect rect);
}
