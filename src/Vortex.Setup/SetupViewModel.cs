using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Vortex.Core;
using Vortex.Engine;
using Vortex.Presentation;
using Vortex.Recovery;
using Vortex.Windows;

namespace Vortex.Setup;

public sealed class SetupViewModel(bool backupOnly, bool startWithImport, bool firstLogon = false) : ViewModel
{
    private enum Stage { Welcome, CleanReadiness, Backup, Media, Existing, Health }
    private Stage stage;
    private bool clean;
    private bool busy;
    public bool Initialized { get; private set; }
    private bool backupConfirmed;
    private bool dataLossAcknowledged;
    private Edition edition = Edition.Hybrid;
    private Profile profile = Profile.Balanced;
    private string status = "Starting VORTEX Setup.";
    private CancellationTokenSource? running;
    private WindowsPlatform? platform;
    private SystemReport? system;
    private CompatibilityResult? compatibility;
    private VortexConfiguration? importedConfiguration;
    private bool holdingImportedSelections;
    private readonly List<DisplayRow> choices = [];
    private readonly List<string> sources = [];
    private readonly DisplayRow[] checklist = BackupService.Checklist.Select(item => new DisplayRow { Title = item, Selectable = true }).ToArray();
    private BackupResult? lastBackup;
    private string? exported;

    public string Warning => "WARNING: A clean Windows installation can permanently erase your personal files, applications, settings and saved data. Back up everything important before continuing.";
    public string Version => VortexPaths.Version;
    public ImageSource? Banner { get; } = DesktopUi.Brand("assets/banners/vortex-wordmark.png");
    public ImageSource? Icon { get; } = DesktopUi.Brand("assets/icons/vortex-256.png");
    public ObservableCollection<DisplayRow> Rows { get; } = [];
    public ObservableCollection<ActionItem> Actions { get; } = [];
    public string Status { get => status; private set => Set(ref status, value); }
    public bool Busy { get => busy; private set { Set(ref busy, value); CommandManager.InvalidateRequerySuggested(); } }
    public bool ShowWarning => clean && stage is Stage.Backup or Stage.Media;
    public bool ShowEdition => stage is Stage.Welcome or Stage.CleanReadiness or Stage.Existing;
    public bool BackupConfirmed { get => backupConfirmed; set => Set(ref backupConfirmed, value); }
    public bool DataLossAcknowledged { get => dataLossAcknowledged; set => Set(ref dataLossAcknowledged, value); }
    public string ModeLabel => clean ? "Fresh Windows installation" : backupOnly ? "Backup wizard" : "Windows deployment";
    public string Title => stage switch
    {
        Stage.Welcome => "Set up VORTEX OS", Stage.CleanReadiness => "Check Windows readiness",
        Stage.Backup => "Back up important files", Stage.Media => "Prepare official installation media",
        Stage.Existing => "Review this Windows installation", _ => "Verify system health"
    };
    public string Subtitle => stage switch
    {
        Stage.Welcome => "Choose an edition and how you want to prepare your Windows installation.",
        Stage.CleanReadiness => "Review hardware, activation, and storage before making a backup.",
        Stage.Backup => "Check each category marked as reviewed. Copy selected files locally or use an existing backup.",
        Stage.Media => "Keep the VORTEX configuration and the backup on storage you can access after setup.",
        Stage.Existing => "VORTEX inventories apps and previews each requested change before applying it.",
        _ => "Review Windows readiness and verify changes recorded by VORTEX."
    };
    public Edition[] Editions { get; } = Enum.GetValues<Edition>();
    public Profile[] Profiles => SelectedEdition switch
    {
        Edition.Gaming => [Profile.Balanced, Profile.Gaming], Edition.Developer => [Profile.Balanced, Profile.Development],
        _ => Enum.GetValues<Profile>()
    };
    public string EditionDescription => SelectedEdition switch
    {
        Edition.Gaming => "Gaming includes Windows gaming settings and optional temporary power profiles.",
        Edition.Developer => "Developer includes opt-in tool setup and storage analysis.",
        _ => "Hybrid includes Gaming and Developer tools with switchable profiles."
    };
    public Edition SelectedEdition
    {
        get => edition;
        set
        {
            if (edition == value) return;
            Set(ref edition, value);
            Changed(nameof(EditionDescription));
            Changed(nameof(Profiles));
            if (!Profiles.Contains(SelectedProfile)) SelectedProfile = Profile.Balanced;
            ResetChoices();
        }
    }
    public Profile SelectedProfile
    {
        get => profile;
        set
        {
            if (profile == value) return;
            Set(ref profile, value);
            ResetChoices();
        }
    }

    public Task InitializeAsync() => ExecuteAsync(async token =>
    {
        platform = await WindowsPlatform.OpenAsync(VortexPaths.Installation, VortexPaths.LocalState, token);
        var current = await platform.Config.LoadAsync(token);
        SelectedEdition = current.Edition;
        SelectedProfile = current.Profile;
        importedConfiguration = current;
        Show(backupOnly ? Stage.Backup : Stage.Welcome);
        Initialized = true;
        if (firstLogon) { Show(Stage.Existing); await ScanAsync(token); Status = "Windows is installed. Choose your VORTEX edition, preview settings, then apply your selection."; }
        else if (startWithImport) await ImportAsync(token);
        else Status = "Choose an installation mode to continue.";
    });

    public void Cancel() => running?.Cancel();

    private void Show(Stage next)
    {
        stage = next;
        foreach (var property in new[] { nameof(Title), nameof(Subtitle), nameof(ShowWarning), nameof(ShowEdition), nameof(ModeLabel) })
            Changed(property);
        Render();
    }

    private void Render()
    {
        Rows.Clear();
        Actions.Clear();
        switch (stage)
        {
            case Stage.Welcome:
                AddRow("Fresh Windows installation", "Recommended for a clean deployment. Prepare a backup, use official Microsoft media, and restore your selection after installing Windows.");
                AddRow("Existing Windows installation", "Keep personal files, drivers, and installed apps. Review compatible changes and save a recovery record.");
                AddAction("Prepare fresh installation", async token =>
                {
                    clean = true;
                    Show(Stage.CleanReadiness);
                    await ScanAsync(token);
                });
                AddAction("Use existing installation", async token =>
                {
                    clean = false;
                    Show(Stage.Existing);
                    await ScanAsync(token);
                });
                AddAction("Import configuration", ImportAsync);
                AddAction("Backup wizard", _ => { Show(Stage.Backup); return Task.CompletedTask; });
                break;
            case Stage.CleanReadiness:
                AddReadiness();
                AddLink("Microsoft hardware requirements", WindowsSettings.MicrosoftRequirements);
                AddLink("Check activation", WindowsSettings.Activation);
                AddLink("Find BitLocker recovery key", WindowsSettings.MicrosoftRecoveryKey);
                AddAction("Open backup checklist", _ => { Show(Stage.Backup); return Task.CompletedTask; }, system is not null);
                AddAction("Back", _ => { clean = false; Show(Stage.Welcome); return Task.CompletedTask; });
                break;
            case Stage.Backup:
                foreach (var item in checklist) Rows.Add(item);
                if (sources.Count > 0) AddRow("Selected copy sources", $"{sources.Count} file(s) or folder(s).");
                if (lastBackup is not null)
                    AddRow("Latest backup", $"{lastBackup.Report.VerifiedFiles.Count} verified file(s) · {DesktopUi.Bytes(lastBackup.Report.VerifiedBytes)} · {lastBackup.Report.Issues.Count} issue(s)",
                        lastBackup.Report.Cancelled ? "Interrupted" : "Report saved");
                AddAction("Add folders", _ => PickSourcesAsync(directory: true));
                AddAction("Add files", _ => PickSourcesAsync(directory: false));
                AddAction("Clear copy selections", _ => { sources.Clear(); Render(); return Task.CompletedTask; }, sources.Count > 0);
                AddAction("Copy and verify to destination", CopyAsync, sources.Count > 0);
                if (lastBackup is not null) AddLink("Open latest backup", lastBackup.Location);
                if (clean) AddAction("Continue to Windows installation", ContinueToMediaAsync);
                AddAction("Back", _ => { Show(clean ? Stage.CleanReadiness : Stage.Welcome); return Task.CompletedTask; });
                break;
            case Stage.Media:
                AddRow("1. Export your VORTEX configuration", exported is null ? "Choose external storage separate from the Windows system drive and installation USB." : "The configuration was saved to the selected location.");
                AddRow("2. Create official Microsoft USB media", "Use Microsoft's Media Creation Tool. The tool can erase the selected USB device. Keep the backup and configuration on a separate device.");
                AddRow("3. Boot Windows Setup", "Use your manufacturer's boot menu. In official Windows Setup, confirm the target from its model and capacity. Disk and installation choices stay in Windows Setup.");
                AddRow("4. Bootstrap VORTEX after Windows is running", "Install Windows updates and device drivers. Run the verified VORTEX installer. Choose Import configuration, check the saved choices, and verify health in VORTEX.");
                BuildChoices();
                foreach (var item in choices) Rows.Add(item);
                AddAction("Save configuration externally", ExportAsync);
                AddAction("Start Windows reinstall from ISO", LaunchWindowsSetupAsync);
                AddLink("Official Windows 11 media", WindowsSettings.MicrosoftMedia);
                AddLink("Official Windows 10 media", WindowsSettings.MicrosoftWindows10Media);
                AddLink("Microsoft USB instructions", WindowsSettings.MicrosoftUsbGuide);
                AddAction("Back to backup checklist", _ => { Show(Stage.Backup); return Task.CompletedTask; });
                break;
            case Stage.Existing:
                AddReadiness();
                BuildChoices();
                foreach (var item in choices) Rows.Add(item);
                AddAction("Inventory installed applications", ApplicationsAsync, system is not null);
                AddAction("Preview selected changes", PreviewAsync, system is not null);
                AddAction("Save edition and profile", SaveConfigurationAsync, platform is not null);
                AddAction("Apply selected changes", ApplyAsync, system is not null);
                AddAction("Verify health", HealthAsync, system is not null);
                AddAction("Back", _ => { Show(Stage.Welcome); return Task.CompletedTask; });
                break;
            case Stage.Health:
                AddReadiness();
                AddAction("Recheck health", HealthAsync, system is not null);
                AddAction("Open Control Centre", _ => { WindowsInventory.Open(Path.Combine(VortexPaths.Installation, "Vortex.ControlCentre.exe")); return Task.CompletedTask; });
                AddAction("Back to review", _ => { Show(Stage.Existing); return Task.CompletedTask; });
                break;
        }
    }

    private async Task LaunchWindowsSetupAsync(CancellationToken token)
    {
        if (!BackupConfirmed || !DataLossAcknowledged)
            throw new InvalidOperationException("Review your backup and data-loss acknowledgements first.");
        var picker = new OpenFileDialog { Title = "Select your VORTEX Windows ISO", Filter = "Windows ISO (*.iso)|*.iso", CheckFileExists = true };
        if (picker.ShowDialog() != true) return;
        if (!DesktopUi.Confirm("Start Windows Setup from this ISO?\n\n" + picker.FileName +
            "\n\nA reinstall can remove personal files and applications. Keep your verified backup and BitLocker recovery key on a separate device. Windows Setup controls all installation choices. This will not reboot or erase a drive automatically.")) return;
        var literal = picker.FileName.Replace("'", "''");
        var script = "$ErrorActionPreference='Stop'; $image=Mount-DiskImage -ImagePath '" + literal +
            "' -PassThru; $volume=$image | Get-Volume | Where-Object DriveLetter | Select-Object -First 1; " +
            "if (!$volume) { throw 'ISO has no drive letter.' }; $setup=Join-Path ($volume.DriveLetter + ':\\') 'setup.exe'; " +
            "if (!(Test-Path -LiteralPath $setup)) { throw 'The ISO does not contain Windows Setup.' }; " +
            "Start-Process -FilePath $setup -Verb RunAs";
        var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        foreach (var arg in new[] { "-NoProfile", "-EncodedCommand", Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)) }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Unable to start Windows Setup launcher.");
        var error = process.StandardError.ReadToEndAsync(token);
        await process.WaitForExitAsync(token);
        if (process.ExitCode != 0) throw new IOException("Windows Setup did not start. " + await error);
        Status = "Windows Setup launched. The ISO remains mounted while setup uses it. Review the installation choices in Windows Setup.";
    }

    private void AddReadiness()
    {
        if (system is null) return;
        AddRow("Windows", $"{system.Windows} · {system.DisplayVersion} · build {system.Build}.{system.Revision}", system.Architecture.ToString());
        AddRow("Hardware", $"{system.Cpu} · {DesktopUi.Bytes(system.RamBytes)} RAM · TPM {system.Tpm} {system.TpmVersion} · Secure Boot {system.SecureBoot}");
        if (stage == Stage.CleanReadiness)
        {
            var minimumMemory = system.RamBytes >= 4L << 30 ? "at least 4 GB" : "below 4 GB or unknown";
            var minimumDisk = system.Volumes.Any(item => item.Kind == "Fixed" && item.TotalBytes >= 64_000_000_000)
                ? "a fixed volume of at least 64 GB" : "no fixed volume of at least 64 GB detected";
            AddRow("Basic Windows 11 checks", $"Memory {minimumMemory} · {minimumDisk} · {system.LogicalProcessors} visible logical processors. Use Microsoft's compatibility tools to confirm CPU, firmware, and the target device.");
        }
        AddRow("Activation and encryption", $"Activation {system.Activation} · BitLocker {system.BitLocker}. Keep a copy of the recovery key if encryption is in use.");
        AddRow("Compatibility", compatibility?.Message ?? "Pending");
        foreach (var disk in system.PhysicalDisks) AddRow(disk.Model, $"{disk.Interface} · {DesktopUi.Bytes(disk.Size)}");
        foreach (var volume in system.Volumes) AddRow(volume.Root, $"{DesktopUi.Bytes(volume.FreeBytes)} available of {DesktopUi.Bytes(volume.TotalBytes)}", volume.Kind);
    }

    private void BuildChoices()
    {
        if (choices.Count > 0 || platform is null || !platform.Playbooks.Editions.TryGetValue(SelectedEdition, out var playbook)) return;
        var selection = importedConfiguration?.Edition == SelectedEdition && importedConfiguration.Profile == SelectedProfile
            ? importedConfiguration.Selection : [];
        var recommended = SelectedProfile == Profile.Gaming ? "power.gaming" : "power.balanced";
        foreach (var operation in playbook.Operations)
        {
            var runtimeGuarded = operation.RuntimeGuarded;
            choices.Add(new()
            {
                Id = operation.Id, Title = operation.Name, Detail = operation.Description, Selectable = true,
                Selected = selection.Length > 0 ? selection.Contains(operation.Id) : operation.Id == recommended || (clean && operation.Id == "appearance.vortex"),
                Status = runtimeGuarded ? "Runtime guarded" : compatibility?.CanApply(operation.Id) == true
                    ? $"{operation.Risk} risk" : "Diagnostic only"
            });
        }
    }

    private VortexConfiguration Selection() => new(SelectedEdition, SelectedProfile,
        choices.Where(item => item.Selected).Select(item => item.Id).ToArray());

    private void ResetChoices()
    {
        if (holdingImportedSelections) return;
        importedConfiguration = null;
        choices.Clear();
        if (stage == Stage.Existing) Render();
    }

    private async Task ScanAsync(CancellationToken token)
    {
        system = await platform!.Inventory.ScanAsync(token);
        compatibility = platform.Compatible(system);
        choices.Clear();
        Render();
        Status = compatibility.Message;
    }

    private async Task ImportAsync(CancellationToken token)
    {
        var dialog = new OpenFileDialog { Filter = "VORTEX configuration|*.vortex-config.json|JSON file|*.json" };
        if (dialog.ShowDialog() != true) return;
        var config = await ConfigurationStore.ImportAsync(dialog.FileName, token);
        platform!.Playbooks.Order(config.Edition, config.Selection);
        holdingImportedSelections = true;
        try { SelectedEdition = config.Edition; SelectedProfile = config.Profile; }
        finally { holdingImportedSelections = false; }
        importedConfiguration = config;
        clean = false;
        Show(Stage.Existing);
        await ScanAsync(token);
        Status = "Imported choices are ready to preview.";
    }

    private Task PickSourcesAsync(bool directory)
    {
        if (directory)
        {
            var picker = new OpenFolderDialog { Multiselect = true, Title = "Select folders to copy" };
            if (picker.ShowDialog() == true) sources.AddRange(picker.FolderNames);
        }
        else
        {
            var picker = new OpenFileDialog { Multiselect = true, Title = "Select files to copy" };
            if (picker.ShowDialog() == true) sources.AddRange(picker.FileNames);
        }
        Render();
        return Task.CompletedTask;
    }

    private async Task CopyAsync(CancellationToken token)
    {
        var destination = DesktopUi.PickFolder("Choose a local or external backup destination");
        if (destination is null) return;
        var progress = new Progress<BackupProgress>(item => Status = $"Verified {item.Files:N0} file(s) · {DesktopUi.Bytes(item.VerifiedBytes)}.");
        lastBackup = await new BackupService().CopyAsync(sources, destination, progress, token);
        Render();
        Status = $"Backup report saved with {lastBackup.Report.Issues.Count} issue(s). Review the destinations and any skipped files.";
    }

    private Task ContinueToMediaAsync(CancellationToken _)
    {
        if (!BackupConfirmed || !DataLossAcknowledged || checklist.Any(item => !item.Selected))
        {
            Status = "Review every checklist category and acknowledge both backup status and potential data loss.";
            return Task.CompletedTask;
        }
        Show(Stage.Media);
        return Task.CompletedTask;
    }

    private async Task ExportAsync(CancellationToken token)
    {
        var folder = DesktopUi.PickFolder("Select external storage for VORTEX configuration");
        if (folder is null) return;
        if (Path.GetPathRoot(folder)?.Equals(Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase) != false)
            throw new InvalidDataException("Select storage outside the Windows system drive.");
        var destination = Path.Combine(folder, "Vortex.vortex-config.json");
        if (File.Exists(destination) && !DesktopUi.Confirm("Replace the existing VORTEX configuration at the selected destination?")) return;
        var config = Selection();
        config.Validate();
        platform!.Playbooks.Order(config.Edition, config.Selection);
        await VortexJson.WriteAsync(destination, config, token);
        exported = destination;
        Render();
        Status = "Configuration saved for post-installation import.";
    }

    private async Task ApplicationsAsync(CancellationToken token)
    {
        var applications = await Task.Run(WindowsInventory.Applications, token);
        Render();
        foreach (var app in applications) AddRow(app.Name, app.Version, "Installed");
        Status = $"Found {applications.Length} desktop applications.";
    }

    private async Task PreviewAsync(CancellationToken token)
    {
        var plan = await platform!.Engine.PreviewAsync(Selection(), system!, compatibility!, token);
        Render();
        foreach (var item in plan) AddRow(item.Name, item.Reason, item.State.ToString());
        Status = $"Previewed {plan.Count} change(s).";
    }

    private async Task SaveConfigurationAsync(CancellationToken token)
    {
        var config = Selection();
        platform!.Playbooks.Order(config.Edition, config.Selection);
        await platform.Config.SaveAsync(config, token);
        Status = "VORTEX configuration saved. Windows settings were not changed.";
    }

    private async Task ApplyAsync(CancellationToken token)
    {
        var config = Selection();
        var plan = await platform!.Engine.PreviewAsync(config, system!, compatibility!, token);
        var blocked = plan.Where(item => item.State == PreviewState.Blocked).ToArray();
        var applicable = plan.Where(item => item.State != PreviewState.Blocked).ToArray();
        if (applicable.Length == 0)
        {
            await PreviewAsync(token);
            Status = "No applicable selection. Review the preview.";
            return;
        }
        var confirmation = blocked.Length == 0
            ? "Apply these selections?\n\n" + string.Join("\n", applicable.Select(item => item.Name))
            : "Some selections are unavailable on this Windows build and will be skipped.\n\n" +
              "Apply only these supported selections?\n" + string.Join("\n", applicable.Select(item => item.Name)) +
              "\n\nSkipped:\n" + string.Join("\n", blocked.Select(item => item.Name));
        if (!DesktopUi.Confirm(confirmation)) return;
        var progress = new Progress<OperationEvent>(item => Status = $"{item.Stage}: {item.Operation} — {item.Message}");
        var applicableConfig = config with { Selection = applicable.Select(item => item.Id).ToArray() };
        await platform.Engine.ApplyAsync(applicableConfig, system!, compatibility!, progress, token);
        await platform.Config.SaveAsync(config, token);
        await HealthAsync(token);
        if (blocked.Length > 0) Status = $"Applied supported selections; skipped {blocked.Length} unsupported selection(s).";
    }

    private async Task HealthAsync(CancellationToken token)
    {
        Show(Stage.Health);
        await ScanAsync(token);
        var verification = await platform!.Engine.VerifyAsync(token);
        foreach (var item in verification) AddRow(item.Operation, item.Message, item.Stage);
        AddRow("Pending restart", system!.PendingRestart switch { true => "Windows reports a pending restart.", false => "Windows reported no pending restart.", _ => "Windows did not report restart status." });
        Status = $"Windows scan and journal verification complete. Reviewed {verification.Count} recorded setting(s).";
    }

    private async Task ExecuteAsync(Func<CancellationToken, Task> action)
    {
        if (Busy) return;
        using var source = new CancellationTokenSource();
        running = source;
        Busy = true;
        try { await action(source.Token); }
        catch (OperationCanceledException) { Status = "Operation cancelled."; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Status = ex.Message; }
        finally { Busy = false; running = null; }
    }

    private void AddRow(string title, string detail, string badge = "") => Rows.Add(new() { Title = title, Detail = detail, Status = badge });
    private void AddAction(string label, Func<CancellationToken, Task> action, bool allowed = true) =>
        Actions.Add(new(label, new UiCommand(() => ExecuteAsync(action), () => allowed && !Busy)));
    private void AddLink(string label, string target) =>
        AddAction(label, _ => { WindowsInventory.Open(target); return Task.CompletedTask; });
}
