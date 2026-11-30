using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using Vortex.Core;
using Vortex.Engine;
using Vortex.Presentation;
using Vortex.Recovery;
using Vortex.Updater;
using Vortex.Windows;

namespace Vortex.ControlCentre;

public sealed partial class ControlViewModel : ViewModel, IDisposable
{
    private readonly bool portable;
    private readonly NativeMetrics telemetry = new();
    private WindowsPlatform? platform;
    private SystemReport? system;
    private CompatibilityResult? compatible;
    private VortexConfiguration configuration = VortexConfiguration.Default;
    private UpdatePreferences updatePreferences = new();
    private GitHubUpdates? updates;
    private CancellationTokenSource? running;
    private NavItem? selectedPage;
    private bool busy;
    private Edition editionChoice = Edition.Hybrid;
    private Profile profileChoice = Profile.Balanced;
    private string subtitle = "";
    private string status = "Starting VORTEX.";
    private string? updateSummary;
    private AvailableRelease? available;
    private int applied;
    private long reclaimedBytes;
    public bool Initialized { get; private set; }
    private readonly List<DisplayRow> optimisations = [];

    public ControlViewModel(bool portable)
    {
        this.portable = portable;
        selectedPage = Navigation[0];
        Rebuild();
    }

    public NavItem[] Navigation { get; } =
    [
        new("Overview","\uE80F"), new("Optimisation","\uE9D9"), new("Gaming","\uE7FC"), new("Development","\uE943"),
        new("Applications","\uE71D"), new("Services","\uE713"), new("Startup","\uE823"), new("Storage","\uEDA2"),
        new("Updates","\uE895"), new("Recovery","\uE777"), new("Settings","\uE713"), new("About","\uE946")
    ];
    public MetricCard[] Metrics { get; } = [new("CPU"), new("Memory"), new("System drive"), new("Processes")];
    public ObservableCollection<ActionItem> Actions { get; } = [];
    public ObservableCollection<DisplayRow> Rows { get; } = [];
    public ObservableCollection<string> Log { get; } = [];
    public string EditionStamp => $"VORTEX {configuration.Edition}";
    public string Version => VortexPaths.Version;
    public ImageSource? Banner { get; } = DesktopUi.Brand("assets/banners/vortex-wordmark.png");
    public ImageSource? Icon { get; } = DesktopUi.Brand("assets/icons/vortex-64.png");

    public NavItem? SelectedPage
    {
        get => selectedPage;
        set
        {
            if (value is null || value == selectedPage) return;
            Set(ref selectedPage, value);
            Changed(nameof(ShowMetrics));
            Changed(nameof(ShowSettings));
            Changed(nameof(ShowUpdates));
            Rebuild();
        }
    }
    private string Page => SelectedPage?.Label ?? "Overview";
    public bool ShowMetrics => Page is "Overview" or "Gaming";
    public bool ShowSettings => Page == "Settings";
    public bool ShowUpdates => Page == "Updates";
    public bool HasLog => Log.Count > 0;
    public bool Busy { get => busy; private set { Set(ref busy, value); CommandManager.InvalidateRequerySuggested(); } }
    public string Status { get => status; private set => Set(ref status, value); }
    public string Subtitle { get => subtitle; private set => Set(ref subtitle, value); }
    public Edition[] Editions { get; } = Enum.GetValues<Edition>();
    public Profile[] Profiles => EditionChoice switch
    {
        Edition.Gaming => [Profile.Balanced, Profile.Gaming],
        Edition.Developer => [Profile.Balanced, Profile.Development],
        _ => Enum.GetValues<Profile>()
    };
    public Edition EditionChoice
    {
        get => editionChoice;
        set
        {
            Set(ref editionChoice, value);
            Changed(nameof(Profiles));
            if (!Profiles.Contains(ProfileChoice)) ProfileChoice = Profile.Balanced;
        }
    }
    public Profile ProfileChoice { get => profileChoice; set => Set(ref profileChoice, value); }
    public ReleaseChannel[] Channels { get; } = Enum.GetValues<ReleaseChannel>();
    public int[] Hours { get; } = Enumerable.Range(0, 24).ToArray();
    public ReleaseChannel Channel { get => updatePreferences.Channel; set => updatePreferences = updatePreferences with { Channel = value }; }
    public bool Scheduled { get => updatePreferences.Scheduled; set => updatePreferences = updatePreferences with { Scheduled = value }; }
    public bool Alerts { get => updatePreferences.Alerts; set => updatePreferences = updatePreferences with { Alerts = value }; }
    public int QuietStarts { get => updatePreferences.QuietStarts; set => updatePreferences = updatePreferences with { QuietStarts = value }; }
    public int QuietEnds { get => updatePreferences.QuietEnds; set => updatePreferences = updatePreferences with { QuietEnds = value }; }

    public Task InitializeAsync() => RunAsync(async token =>
    {
        platform = await WindowsPlatform.OpenAsync(VortexPaths.Installation, VortexPaths.LocalState, token);
        configuration = await platform.Config.LoadAsync(token);
        EditionChoice = configuration.Edition;
        ProfileChoice = configuration.Profile;
        Changed(nameof(EditionStamp));
        updatePreferences = await UpdatePreferences.LoadAsync(VortexPaths.LocalState, token);
        foreach (var property in new[] { nameof(Channel), nameof(Scheduled), nameof(Alerts), nameof(QuietStarts), nameof(QuietEnds) })
            Changed(property);
        updates = await UpdateUi.OpenAsync(token);
        await ScanAsync(token);
        Initialized = true;
    });

    public void RequestCancellation() => running?.Cancel();
    public void ResetMetrics() => telemetry.Reset();

    public void SampleMetrics()
    {
        if (!ShowMetrics) return;
        var sample = telemetry.Sample();
        SetMetric(Metrics[0], sample.CpuPercent);
        SetMetric(Metrics[1], sample.MemoryPercent);
        Metrics[3].Value = sample.ProcessCount >= 0 ? sample.ProcessCount.ToString("N0") : "—";
        var root = Path.GetPathRoot(Environment.SystemDirectory);
        var volume = system?.Volumes.FirstOrDefault(item => item.Root.Equals(root, StringComparison.OrdinalIgnoreCase));
        SetMetric(Metrics[2], volume is { TotalBytes: > 0 } ? (1 - (double)volume.FreeBytes / volume.TotalBytes) * 100 : null);
        static void SetMetric(MetricCard metric, double? value)
        {
            metric.Value = value is null ? "—" : $"{value:N0}%";
            metric.Level = value ?? 0;
        }
    }

    private async Task ScanAsync(CancellationToken token)
    {
        if (platform is null) return;
        Status = "Reading Windows and hardware inventory.";
        system = await platform.Inventory.ScanAsync(token);
        compatible = platform.Compatible(system);
        applied = (await platform.Journal.ReadAsync(token)).Count(item => item.Status == ChangeStatus.Applied);
        SampleMetrics();
        Rebuild();
        Status = compatible.Message;
    }

    private void AddLink(string title, string target) => AddAction(title, _ =>
    {
        WindowsInventory.Open(target);
        return Task.CompletedTask;
    });

    private void AddAction(string title, Func<CancellationToken, Task> action, bool allowed = true) =>
        Actions.Add(new(title, Command(action, allowed)));

    private void AddRow(string title, string detail, string right = "", string actionLabel = "",
        Func<CancellationToken, Task>? action = null, bool allowed = true) => Rows.Add(new()
        { Title = title, Detail = detail, Status = right, ActionLabel = actionLabel, Action = action is null ? null : Command(action, allowed) });

    private UiCommand Command(Func<CancellationToken, Task> action, bool allowed) =>
        new(() => RunAsync(action), () => allowed && !Busy);

    private IProgress<OperationEvent> Progress() => new Progress<OperationEvent>(item =>
    {
        Log.Add($"{item.Stage} · {item.Operation} · {item.Message}");
        if (Log.Count > 100) Log.RemoveAt(0);
        Changed(nameof(HasLog));
    });

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (Busy) return;
        using var source = new CancellationTokenSource();
        running = source;
        Busy = true;
        try { await action(source.Token); }
        catch (OperationCanceledException) { Status = "Operation stopped."; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Status = ex.Message; }
        finally { running = null; Busy = false; }
    }

    public void Dispose()
    {
        RequestCancellation();
        updates?.Dispose();
    }
}
