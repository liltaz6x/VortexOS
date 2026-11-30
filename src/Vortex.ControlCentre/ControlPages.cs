using Vortex.Core;
using Vortex.Presentation;
using Vortex.Windows;

namespace Vortex.ControlCentre;

public sealed partial class ControlViewModel
{
    private void Rebuild()
    {
        Rows.Clear();
        Actions.Clear();
        var ready = platform is not null;
        switch (Page)
        {
            case "Overview":
                Subtitle = "Live resource usage, hardware, and Windows readiness.";
                AddAction("Refresh system scan", ScanAsync, ready);
                AddAction("Check pending Windows updates", ReadWindowsUpdatesAsync, ready);
                if (system is null) break;
                AddRow("Windows", $"{system.Windows} · {system.DisplayVersion} · Build {system.Build}.{system.Revision}", system.Architecture.ToString());
                AddRow("Processor", $"{system.Cpu} · {system.CpuManufacturer} · {system.LogicalProcessors} logical processors");
                AddRow("Graphics", system.Gpus.Length == 0 ? "Unavailable" : string.Join(" · ", system.Gpus.Select(item => item.Name)));
                AddRow("Installed memory", system.RamBytes > 0 ? DesktopUi.Bytes(system.RamBytes) : "Unavailable");
                AddRow("Windows readiness", $"Virtualisation {system.Virtualisation} · TPM {system.Tpm} {system.TpmVersion} · Secure Boot {system.SecureBoot} · BitLocker {system.BitLocker}");
                AddRow("VORTEX activity", $"{applied} applied change(s) · {DesktopUi.Bytes(reclaimedBytes)} reclaimed this session", $"{configuration.Edition} · {configuration.Profile}");
                AddRow("Pending updates", updateSummary ?? "Check the Windows Update cache for the current result.",
                    system.PendingRestart switch { true => "Restart pending", false => "No restart reported", _ => "Restart state unknown" });
                AddRow("Compatibility", compatible?.Message ?? "Scan pending.");
                break;
            case "Optimisation":
                Subtitle = "Review and apply validated Windows changes.";
                AddAction("System scan", ScanAsync, ready);
                AddAction("Preview selected", PreviewAsync, ready);
                AddAction("Apply selected", ApplyAsync, ready && !portable);
                AddLink("Privacy preferences", WindowsSettings.Privacy);
                AddLink("Windows recommendations", WindowsSettings.Recommendations);
                BuildOptimisations();
                foreach (var row in optimisations) Rows.Add(row);
                break;
            case "Gaming":
                Subtitle = "Manage native Windows gaming settings and measure live system activity.";
                AddLink("Game Mode", WindowsSettings.Gaming);
                AddLink("Game recording", WindowsSettings.Capture);
                AddLink("Windows power settings", WindowsSettings.Power);
                AddAction("Find running game", ShowProcessesAsync, ready);
                AddRow("Graphics adapters", system?.Gpus.Length > 0 ? string.Join(" · ", system.Gpus.Select(item => item.Name)) : "Unavailable");
                AddRow("Temporary sessions", "High performance requires AC power and an available scheme. VORTEX restores the previous scheme when the selected process closes.");
                AddRow("Gaming compatibility", "Playbooks preserve launchers, device drivers, anti-cheat services and VR runtimes. Integration testing is pending.");
                break;
            case "Development":
                Subtitle = "Choose individual development tools and inspect the storage they use.";
                AddAction("Open project in VS Code", _ => OpenProjectAsync(DeveloperTools.OpenEditor));
                AddAction("Open Windows Terminal", _ => OpenProjectAsync(DeveloperTools.OpenTerminal));
                AddAction("Analyse caches", ScanStorageAsync);
                AddAction("Scan project folder", ScanProjectAsync);
                AddLink("Windows optional features", WindowsSettings.OptionalFeatures);
                AddRow("WSL2, Docker and Hyper-V", $"Virtualisation {system?.Virtualisation.ToString() ?? "Unknown"}. Manage optional features in Windows. VORTEX preserves development environments.");
                foreach (var tool in DeveloperTools.Catalog)
                    AddRow(tool.Name, tool.PackageId, DeveloperTools.IsOnPath(tool.Command) ? "Command found" : "Command unavailable",
                        "Install with WinGet", async token =>
                        {
                            if (DesktopUi.Confirm($"Request {tool.Name} from WinGet? Review the publisher and installer prompts."))
                                await Task.Run(() => DeveloperTools.Install(tool.PackageId), token);
                        }, !portable && compatible?.State == MatchState.Validated &&
                            configuration.Edition is Edition.Developer or Edition.Hybrid);
                break;
            case "Applications":
                Subtitle = "Review desktop software and per-user Windows packages.";
                AddAction("Scan installed apps", ReadApplicationsAsync, ready);
                AddLink("Windows installed apps", WindowsSettings.Apps);
                AddLink("Optional Windows features", WindowsSettings.OptionalFeatures);
                AddRow("Removal and reinstallation", "Review apps individually in Windows. Use the Microsoft Store or the original publisher to reinstall eligible apps. VORTEX preserves frameworks and Store dependencies.");
                break;
            case "Services":
                Subtitle = "Inspect Windows service state and startup configuration.";
                AddAction("Read Windows services", ReadServicesAsync, ready);
                AddRow("Service classifications", "Protected services support essential workflows. Identified optional feature services are listed for inventory. Other services remain unknown.");
                break;
            case "Startup":
                Subtitle = "Review startup registrations and manage enabled items in Windows.";
                AddAction("Scan startup entries", ReadStartupAsync);
                AddLink("Manage startup apps", WindowsSettings.Startup);
                AddLink("Manage app background access", WindowsSettings.Background);
                break;
            case "Storage":
                Subtitle = "Estimate storage by category before choosing what to clean up.";
                AddAction("Analyse storage", ScanStorageAsync);
                AddAction("Review staged VORTEX installers", InspectCacheAsync, !portable);
                AddLink("Windows storage settings", WindowsSettings.Storage);
                AddLink("Windows cleanup recommendations", WindowsSettings.TemporaryFiles);
                if (system is not null)
                    foreach (var drive in system.Volumes)
                        AddRow(drive.Root, $"{DesktopUi.Bytes(drive.TotalBytes - drive.FreeBytes)} used of {DesktopUi.Bytes(drive.TotalBytes)}", drive.Kind);
                break;
            case "Updates":
                Subtitle = "Check signed VORTEX releases and configure independent alerts.";
                AddAction("Check for VORTEX updates", token => CheckUpdateAsync(false, token), updates is not null);
                AddAction("Save update preferences", SaveUpdatesAsync, updates is not null && !portable);
                AddAction("Find a previous release", token => CheckUpdateAsync(true, token), updates is not null && !portable);
                AddLink("Open Windows Update", WindowsSettings.Update);
                if (updates is null) AddRow("Release feed unavailable", "A repository and signing public key must be configured at build time.");
                if (available is not null) ShowRelease(available);
                break;
            case "Recovery":
                Subtitle = "Inspect applied changes, verify settings, and restore previous values.";
                AddAction("Load change history", ReadHistoryAsync, ready);
                AddAction("Verify applied changes", VerifyAsync, ready);
                AddAction("Roll back all changes", token => RollbackAsync(null, token), ready && !portable && compatible?.State == MatchState.Validated);
                AddAction("Export diagnostics", ExportReportAsync, ready && system is not null);
                AddLink("Open System Protection", "SystemPropertiesProtection.exe");
                AddAction("Open backup wizard", _ => OpenSetupAsync("--backup"), !portable);
                AddAction("Open backup destination", _ =>
                {
                    var folder = DesktopUi.PickFolder("Select a VORTEX backup destination");
                    if (folder is not null) WindowsInventory.Open(folder);
                    return Task.CompletedTask;
                });
                AddAction("Restore previous edition and profile", RestoreConfigurationAsync, ready && !portable);
                AddRow("Recovery", "The journal needs the recorded previous setting. A conflicting external change requires manual review. Windows restore points depend on System Protection.");
                break;
            case "Settings":
                Subtitle = "Switch editions and profiles or export your configuration.";
                AddAction("Save edition and profile", SaveConfigurationAsync, ready && !portable);
                AddAction("Export configuration", ExportConfigurationAsync, ready);
                AddAction("Import in Setup", _ => OpenSetupAsync("--import"), !portable);
                AddRow("Profiles", "Profiles suggest reversible selections. Open Optimisation to review and apply them.");
                break;
            case "About":
                Subtitle = "Your system. Unleashed.";
                AddRow($"VORTEX OS {Version}", "A free, open-source Windows optimisation and deployment platform.", "MIT");
                AddRow("Mode", portable ? "Portable diagnostics" : "Installed Control Centre");
                AddRow("Release validation", "Compatibility and implementation evidence are recorded in the project documentation.");
                break;
        }
    }
}
