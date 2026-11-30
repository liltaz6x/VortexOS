using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using Vortex.Core;
using Vortex.Engine;
using Vortex.Presentation;
using Vortex.Recovery;
using Vortex.Updater;
using Vortex.Windows;

namespace Vortex.ControlCentre;

public sealed partial class ControlViewModel
{
    private void BuildOptimisations()
    {
        if (optimisations.Count != 0 || platform is null || !platform.Playbooks.Editions.TryGetValue(configuration.Edition, out var playbook)) return;
        var suggestedPower = configuration.Profile == Profile.Gaming ? "power.gaming" : "power.balanced";
        var selection = configuration.Selection.Length == 0 ? new[] { suggestedPower } : configuration.Selection;
        foreach (var item in playbook.Operations)
            optimisations.Add(new()
            {
                Id = item.Id, Title = item.Name, Detail = $"{item.Description} {item.Rollback}",
                Status = item.RuntimeGuarded ? "Runtime guarded" : compatible?.CanApply(item.Id) == true
                    ? $"{item.Risk} risk" : "Diagnostic only",
                Selectable = true, Selected = selection.Contains(item.Id)
            });
    }

    private VortexConfiguration SelectedConfiguration() => configuration with
    {
        Selection = optimisations.Where(item => item.Selected).Select(item => item.Id).ToArray()
    };

    private async Task PreviewAsync(CancellationToken token)
    {
        if (platform is null || system is null || compatible is null) return;
        var plan = await platform.Engine.PreviewAsync(SelectedConfiguration(), system, compatible, token);
        if (Page != "Optimisation") return;
        Rebuild();
        foreach (var item in plan) AddRow(item.Name, item.Reason, item.State == PreviewState.AlreadySet ? "Already active" : item.State.ToString());
        if (plan.Any(item => item.Id == "appearance.vortex" && item.State == PreviewState.Blocked))
            AddAction("Open background settings", _ => { WindowsInventory.Open("ms-settings:personalization-background"); return Task.CompletedTask; });
        Status = $"Previewed {plan.Count} change(s).";
    }

    private async Task ApplyAsync(CancellationToken token)
    {
        if (platform is null || system is null || compatible is null) return;
        var selected = SelectedConfiguration();
        if (selected.Selection.Length == 0) { Status = "Select one or more changes first."; return; }
        var plan = await platform.Engine.PreviewAsync(selected, system, compatible, token);
        var blocked = plan.Where(item => item.State == PreviewState.Blocked).ToArray();
        var applicable = plan.Where(item => item.State != PreviewState.Blocked).ToArray();
        if (applicable.Length == 0)
        {
            await PreviewAsync(token);
            Status = "No selected change is currently supported. Review the preview.";
            return;
        }
        var confirmation = blocked.Length == 0
            ? "Apply these selections?\n\n" + string.Join("\n", applicable.Select(item => item.Name))
            : "Some selections are unavailable on this Windows build and will be skipped.\n\n" +
              "Apply only these supported selections?\n" + string.Join("\n", applicable.Select(item => item.Name)) +
              "\n\nSkipped:\n" + string.Join("\n", blocked.Select(item => item.Name));
        if (!DesktopUi.Confirm(confirmation)) return;
        var applicableConfig = selected with { Selection = applicable.Select(item => item.Id).ToArray() };
        var result = await platform.Engine.ApplyAsync(applicableConfig, system, compatible, Progress(), token);
        await platform.Config.SaveAsync(selected, token);
        configuration = selected;
        await ScanAsync(token);
        Status = $"{result.Applied} applied, {result.AlreadySet} already active, {blocked.Length} unsupported skipped. Restart {(result.RestartRequired ? "required" : "not required")}.";
    }

    private async Task ReadWindowsUpdatesAsync(CancellationToken token)
    {
        var result = await platform!.Inventory.UpdatesAsync(token);
        updateSummary = $"{result.Titles.Length} pending in the local Windows Update cache.";
        if (Page == "Overview")
        {
            Rebuild();
            foreach (var item in result.Titles) AddRow(item, result.Source);
        }
        Status = updateSummary;
    }

    private async Task ReadApplicationsAsync(CancellationToken token)
    {
        var apps = await Task.Run(WindowsInventory.Applications, token);
        if (Page != "Applications") return;
        Rebuild();
        foreach (var item in apps) AddRow(item.Name, string.IsNullOrWhiteSpace(item.Version) ? "No version reported" : item.Version, "Desktop");
        var packages = await platform!.Inventory.PackagesAsync(token);
        if (Page != "Applications") return;
        foreach (var item in packages) AddRow(item.Name, item.Publisher, "Windows package");
        Status = $"Found {apps.Length} desktop app(s) and {packages.Length} package(s).";
    }

    private async Task ReadServicesAsync(CancellationToken token)
    {
        var services = await platform!.Inventory.ServicesAsync(token);
        if (Page != "Services") return;
        Rebuild();
        foreach (var item in services) AddRow(item.DisplayName, $"{item.Name} Â· {item.State} Â· {item.StartMode}", item.Classification);
        Status = $"Found {services.Length} Windows services.";
    }

    private async Task ReadStartupAsync(CancellationToken token)
    {
        var items = await Task.Run(WindowsInventory.Startup, token);
        if (Page != "Startup") return;
        Rebuild();
        foreach (var item in items) AddRow(item.Name, item.Source);
        Status = $"Found {items.Length} entries in Run keys and Startup folders.";
    }

    private async Task ScanStorageAsync(CancellationToken token)
    {
        var originalPage = Page;
        var storage = await StorageInventory.ScanAsync(token);
        if (Page != originalPage) return;
        Rebuild();
        foreach (var item in storage) AddRow(item.Category, $"{item.FileCount:N0} files Â· {item.Skipped:N0} skipped", DesktopUi.Bytes(item.Bytes));
        Status = "Storage scan complete. Estimates cover readable files.";
    }

    private Task InspectCacheAsync(CancellationToken token)
    {
        var cache = new UpdateCache(Path.Combine(VortexPaths.LocalState, "updates"));
        var items = cache.Inspect();
        Rebuild();
        if (items.Length == 0)
        {
            Status = "No staged VORTEX installers are available for cleanup.";
            return Task.CompletedTask;
        }
        var choices = items.Select(item => (Item: item, Row: new DisplayRow
            { Title = $"Staged VORTEX installer {item.Version}", Status = DesktopUi.Bytes(item.Bytes), Selectable = true })).ToArray();
        foreach (var choice in choices) Rows.Add(choice.Row);
        AddAction("Remove selected installers", async ct =>
        {
            var selected = choices.Where(choice => choice.Row.Selected).Select(choice => choice.Item).ToArray();
            if (selected.Length == 0) { Status = "Select at least one staged installer."; return; }
            var estimate = selected.Sum(item => item.Bytes);
            if (!DesktopUi.Confirm($"Permanently remove {DesktopUi.Bytes(estimate)} of selected VORTEX installers?")) return;
            var reclaimed = await Task.Run(() => cache.Reclaim(selected), ct);
            reclaimedBytes += reclaimed;
            if (Page == "Storage") await InspectCacheAsync(ct);
            Status = $"Removed {DesktopUi.Bytes(reclaimed)} of cached installer data.";
        });
        Status = $"Found {DesktopUi.Bytes(items.Sum(item => item.Bytes))} of staged installers that can be removed.";
        return Task.CompletedTask;
    }

    private async Task ScanProjectAsync(CancellationToken token)
    {
        var path = DesktopUi.PickFolder("Choose a development project to measure");
        if (path is null) return;
        var result = await Task.Run(() => StorageInventory.Estimate("Selected project", path, token), token);
        if (Page == "Development") AddRow(result.Category, $"{result.FileCount:N0} files Â· {result.Skipped:N0} skipped", DesktopUi.Bytes(result.Bytes));
        Status = "Project scan complete.";
    }

    private async Task ShowProcessesAsync(CancellationToken token)
    {
        var list = await Task.Run(() =>
        {
            var items = Process.GetProcesses();
            try
            {
                List<(string Name, int Id)> interactive = [];
                foreach (var item in items)
                    try
                    {
                        if (item.Id != Environment.ProcessId && item.MainWindowHandle != IntPtr.Zero)
                            interactive.Add((item.ProcessName, item.Id));
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                return interactive.OrderBy(item => item.Name).ToArray();
            }
            finally { foreach (var item in items) item.Dispose(); }
        }, token);
        if (Page != "Gaming") return;
        Rebuild();
        foreach (var item in list)
            AddRow(item.Name, $"Process {item.Id}", "", "Use profile until exit", ct => FollowGameAsync(item.Id, item.Name, ct),
                !portable && compatible?.CanApply("power.gaming") == true &&
                configuration.Edition is Edition.Gaming or Edition.Hybrid);
        Status = $"Found {list.Length} interactive processes.";
    }

    private async Task FollowGameAsync(int id, string name, CancellationToken token)
    {
        using var process = Process.GetProcessById(id);
        if (process.ProcessName != name || process.HasExited) throw new InvalidOperationException("The selected process closed. Scan again.");
        if (!DesktopUi.Confirm($"Use High performance while {name} runs?")) return;
        var game = new VortexConfiguration(configuration.Edition, Profile.Gaming, ["power.gaming"]);
        var result = await platform!.Engine.ApplyAsync(game, system!, compatible!, Progress(), token);
        try
        {
            Status = $"Watching {name}. The previous power scheme will be restored when it closes.";
            await process.WaitForExitAsync(token);
        }
        finally
        {
            var journal = await platform.Journal.ReadAsync();
            foreach (var entry in journal.Where(item => item.Transaction == result.TransactionId && item.Status == ChangeStatus.Applied).Reverse())
                await platform.Engine.RollbackAsync(entry.Id, Progress());
        }
        Status = "Gaming session ended. Temporary settings were restored.";
    }

    private async Task ReadHistoryAsync(CancellationToken token)
    {
        var entries = await platform!.Journal.ReadAsync(token);
        if (Page != "Recovery") return;
        Rebuild();
        foreach (var item in entries.AsEnumerable().Reverse())
            AddRow(item.Operation, $"{item.At.ToLocalTime():g}", item.Status.ToString(), "Roll back",
                ct => RollbackAsync(item.Id, ct), !portable && platform.Playbooks.Operations.TryGetValue(item.Operation, out var operation) &&
                    operation.CanApply(compatible ?? new(MatchState.Unknown, "Pending", false, new HashSet<string>())) &&
                    item.Status != ChangeStatus.Reverted);
        Status = $"{entries.Count} journal record(s).";
    }

    private async Task VerifyAsync(CancellationToken token)
    {
        var results = await platform!.Engine.VerifyAsync(token);
        if (Page == "Recovery")
            foreach (var item in results) AddRow(item.Operation, item.Message, item.Stage);
        Status = $"Verified {results.Count} setting(s).";
    }

    private async Task RollbackAsync(Guid? id, CancellationToken token)
    {
        if (!DesktopUi.Confirm(id is null ? "Attempt to restore all previous VORTEX settings?" : "Restore this recorded setting?")) return;
        var count = await platform!.Engine.RollbackAsync(id, Progress(), token, compatible);
        applied = (await platform.Journal.ReadAsync(token)).Count(item => item.Status == ChangeStatus.Applied);
        await ReadHistoryAsync(token);
        Status = $"{count} rollback record(s) verified.";
    }

    private async Task ExportReportAsync(CancellationToken token)
    {
        var picker = new SaveFileDialog { Filter = "JSON report|*.json", FileName = "Vortex-diagnostics.json" };
        if (picker.ShowDialog() != true) return;
        await platform!.ExportReportAsync(picker.FileName, system!, token);
        Status = "Diagnostic report saved locally.";
    }

    private async Task SaveConfigurationAsync(CancellationToken token)
    {
        var selection = configuration.Edition == EditionChoice && configuration.Profile == ProfileChoice
            ? configuration.Selection : [];
        var next = new VortexConfiguration(EditionChoice, ProfileChoice, selection);
        await platform!.Config.SaveAsync(next, token);
        configuration = next;
        optimisations.Clear();
        Changed(nameof(EditionStamp));
        Status = $"Saved VORTEX {configuration.Edition} Â· {configuration.Profile}.";
    }

    private async Task RestoreConfigurationAsync(CancellationToken token)
    {
        if (!DesktopUi.Confirm("Restore the previously saved VORTEX edition, profile and selection?")) return;
        var previous = await platform!.Config.RestorePreviousAsync(token);
        if (previous is null) { Status = "No previously saved configuration is available."; return; }
        configuration = previous;
        EditionChoice = previous.Edition;
        ProfileChoice = previous.Profile;
        optimisations.Clear();
        Changed(nameof(EditionStamp));
        Status = $"Restored VORTEX {previous.Edition} Â· {previous.Profile}.";
    }

    private async Task ExportConfigurationAsync(CancellationToken token)
    {
        var picker = new SaveFileDialog { Filter = "VORTEX configuration|*.vortex-config.json", FileName = "Vortex.vortex-config.json" };
        if (picker.ShowDialog() != true) return;
        await VortexJson.WriteAsync(picker.FileName, configuration, token);
        Status = "Configuration exported.";
    }

    private async Task CheckUpdateAsync(bool previous, CancellationToken token)
    {
        available = previous ? await updates!.PreviousAsync(Channel, Version, token) : await updates!.CheckAsync(Channel, Version, token);
        if (Page == "Updates") Rebuild();
        Status = available is null ? "No matching signed release on this channel." : $"Verified release {available.Manifest.Version}.";
    }

    private async Task SaveUpdatesAsync(CancellationToken token)
    {
        var previous = await UpdatePreferences.LoadAsync(VortexPaths.LocalState, token);
        if (Scheduled != previous.Scheduled) WindowsDesktop.ConfigureUpdateTask(Scheduled, Environment.ProcessPath!);
        try { await updatePreferences.SaveAsync(VortexPaths.LocalState, token); }
        catch
        {
            if (Scheduled != previous.Scheduled) WindowsDesktop.ConfigureUpdateTask(previous.Scheduled, Environment.ProcessPath!);
            throw;
        }
        Status = "Update preferences saved.";
    }

    private void ShowRelease(AvailableRelease release)
    {
        AddRow($"Version {release.Manifest.Version}", release.Manifest.Notes, release.Manifest.Channel.ToString(),
            "View release", _ =>
            {
                WindowsInventory.Open(release.ReleasePage);
                return Task.CompletedTask;
            });
        AddAction("Download verified installer", async token =>
        {
            var path = await updates!.DownloadAsync(release, Path.Combine(VortexPaths.LocalState, "updates"), token);
            Status = "Verified installer saved locally.";
            if (portable || !DesktopUi.Confirm($"Open the verified VORTEX installer for {release.Manifest.Version}?")) return;
            await updates.VerifyDownloadedAsync(release, path, token);
            WindowsInventory.Open(path);
        });
    }

    private static Task OpenProjectAsync(Action<string> open)
    {
        var path = DesktopUi.PickFolder("Select project folder");
        if (path is not null) open(path);
        return Task.CompletedTask;
    }

    private static Task OpenSetupAsync(string argument)
    {
        var path = Path.Combine(VortexPaths.Installation, "Vortex.Setup.exe");
        if (!File.Exists(path)) throw new InvalidOperationException("VORTEX Setup is unavailable in this package.");
        var start = new ProcessStartInfo(path);
        start.ArgumentList.Add(argument);
        Process.Start(start)?.Dispose();
        return Task.CompletedTask;
    }
}
