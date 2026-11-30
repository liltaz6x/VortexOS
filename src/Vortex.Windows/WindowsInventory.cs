using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using Vortex.Core;

namespace Vortex.Windows;

public sealed class WindowsInventory
{
    private sealed record InventoryResult(string Windows, string EditionId, string DisplayVersion, int Build, int Revision,
        string Cpu, string CpuManufacturer, long RamBytes, GraphicsDevice[] Gpus, PhysicalDisk[] PhysicalDisks,
        Capability Virtualisation, Capability Tpm, string? TpmVersion, Capability SecureBoot, string BitLocker, string Activation,
        bool? PendingRestart);

    public async Task<SystemReport> ScanAsync(CancellationToken token = default)
    {
        InventoryResult data;
        try
        {
            data = await ReadAsync<InventoryResult>("System", TimeSpan.FromSeconds(30), token);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or JsonException or System.ComponentModel.Win32Exception)
        {
            using var version = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            data = new(Environment.OSVersion.VersionString, version?.GetValue("EditionID") as string ?? "Unknown",
                version?.GetValue("DisplayVersion") as string ?? "Unknown", Environment.OSVersion.Version.Build,
                version?.GetValue("UBR") is int revision ? revision : -1, "Unavailable", "Unavailable", NativeMetrics.TotalMemory(),
                [], [], Capability.Unknown, Capability.Unknown, null, Capability.Unknown, "Unknown", "Unknown", null);
        }
        return new(data.Windows, data.EditionId, data.DisplayVersion, data.Build, data.Revision,
            RuntimeInformation.OSArchitecture, data.Cpu, data.CpuManufacturer, Environment.ProcessorCount, data.RamBytes,
            data.Gpus, ReadVolumes(), data.PhysicalDisks, data.Virtualisation, data.Tpm, data.TpmVersion, data.SecureBoot,
            data.BitLocker, data.Activation, data.PendingRestart);
    }

    public Task<ServiceInfo[]> ServicesAsync(CancellationToken token = default) =>
        ReadAsync<ServiceInfo[]>("Services", TimeSpan.FromSeconds(20), token);

    public Task<PackageInfo[]> PackagesAsync(CancellationToken token = default) =>
        ReadAsync<PackageInfo[]>("Packages", TimeSpan.FromSeconds(20), token);

    public Task<WindowsUpdates> UpdatesAsync(CancellationToken token = default) =>
        ReadAsync<WindowsUpdates>("Updates", TimeSpan.FromSeconds(45), token);

    public static Volume[] ReadVolumes() => DriveInfo.GetDrives().Select(ReadVolume).OfType<Volume>().ToArray();

    public static InstalledApplication[] Applications()
    {
        List<InstalledApplication> found = [];
        const string location = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var key = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = key.OpenSubKey(location);
            foreach (var name in uninstall?.GetSubKeyNames() ?? [])
            {
                using var app = uninstall?.OpenSubKey(name);
                if (app?.GetValue("DisplayName") is string display && app.GetValue("SystemComponent") is not 1)
                    found.Add(new(display, Convert.ToString(app.GetValue("DisplayVersion"), CultureInfo.InvariantCulture) ?? "", hive.ToString()));
            }
        }
        return found.DistinctBy(item => (item.Name, item.Version)).OrderBy(item => item.Name).ToArray();
    }

    public static StartupEntry[] Startup()
    {
        List<StartupEntry> entries = [];
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var run = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run");
            entries.AddRange((run?.GetValueNames() ?? []).Select(name => new StartupEntry(name, hive.ToString() + " Run")));
        }
        foreach (var folder in new[] { Environment.SpecialFolder.Startup, Environment.SpecialFolder.CommonStartup })
        {
            var path = Environment.GetFolderPath(folder);
            if (Directory.Exists(path))
                entries.AddRange(Directory.EnumerateFiles(path).Where(file => !Path.GetFileName(file).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                    .Select(file => new StartupEntry(Path.GetFileNameWithoutExtension(file), folder.ToString())));
        }
        return entries.OrderBy(entry => entry.Name).ToArray();
    }

    public static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();

    private async Task<T> ReadAsync<T>(string section, TimeSpan timeout, CancellationToken token)
    {
        using var script = typeof(WindowsInventory).Assembly.GetManifestResourceStream("Vortex.Windows.Inventory.ps1")
            ?? throw new InvalidOperationException("The compiled inventory script is unavailable.");
        using var source = new StreamReader(script);
        // The section is selected exclusively by the fixed methods above.
        var command = "& {" + await source.ReadToEndAsync(token) + "\n} -Section " + section;
        var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var json = await WindowsProcess.RunAsync(powershell, ["-NoProfile", "-NonInteractive", "-Command", command], timeout, token);
        return JsonSerializer.Deserialize<T>(json, VortexJson.Options) ?? throw new InvalidDataException("Windows returned no inventory data.");
    }

    private static Volume? ReadVolume(DriveInfo drive)
    {
        try
        {
            return drive.IsReady && drive.DriveType is DriveType.Fixed or DriveType.Removable
                ? new(drive.Name, drive.DriveType.ToString(), drive.TotalSize, drive.AvailableFreeSpace) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}

public static class WindowsProcess
{
    public static async Task<string> RunAsync(string executable, IEnumerable<string> arguments, TimeSpan timeout,
        CancellationToken token = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(timeout);
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Windows could not start the command.");
        try
        {
            var stdout = ReadBoundedAsync(process.StandardOutput, deadline.Token);
            var stderr = ReadBoundedAsync(process.StandardError, deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            await stderr;
            var output = await stdout;
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"The Windows operation returned exit code {process.ExitCode}.");
            return output;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new InvalidOperationException("The Windows operation timed out.");
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
            }
        }
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken token)
    {
        const int limit = 4 * 1024 * 1024;
        var output = new StringBuilder();
        var buffer = new char[4096];
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), token)) > 0)
        {
            if (output.Length + count <= limit) output.Append(buffer, 0, count);
            else throw new IOException("Windows returned too much data.");
        }
        return output.ToString();
    }
}
