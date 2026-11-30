using System.IO;
using System.Windows;
using Vortex.Core;
using Vortex.Presentation;
using Vortex.Updater;
using Vortex.Windows;

namespace Vortex.ControlCentre;

public partial class UpdateWindow : Window
{
    private readonly GitHubUpdates client;
    private readonly AvailableRelease release;
    private readonly UpdatePreferences preferences;
    private readonly CancellationTokenSource closing = new();

    public UpdateWindow(GitHubUpdates client, AvailableRelease release, UpdatePreferences preferences)
    {
        this.client = client;
        this.release = release;
        this.preferences = preferences;
        InitializeComponent();
        BrandImage.Source = DesktopUi.Brand("assets/icons/vortex-64.png");
        Versions.Text = $"Current {VortexPaths.Version}    •    Available {release.Manifest.Version}";
        Notes.Text = release.Manifest.Notes;
        Closed += (_, _) => closing.Cancel();
    }

    private async void DownloadClicked(object sender, RoutedEventArgs e)
    {
        Download.IsEnabled = false;
        Feedback.Text = "Downloading and verifying the installer.";
        try
        {
            var path = await client.DownloadAsync(release, Path.Combine(VortexPaths.LocalState, "updates"), closing.Token);
            Feedback.Text = "Verified installer ready.";
            if (!DesktopUi.Confirm($"Open the verified installer for version {release.Manifest.Version}?")) return;
            await client.VerifyDownloadedAsync(release, path, closing.Token);
            WindowsInventory.Open(path);
            Close();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Feedback.Text = ex.Message; }
        finally { Download.IsEnabled = true; }
    }

    private void ViewClicked(object sender, RoutedEventArgs e)
    {
        try { WindowsInventory.Open(release.ReleasePage); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Feedback.Text = ex.Message; }
    }

    private async void SnoozeClicked(object sender, RoutedEventArgs e) =>
        await SaveAndCloseAsync(preferences with { SnoozedUntil = DateTimeOffset.Now.AddHours(6) });

    private async void DismissClicked(object sender, RoutedEventArgs e) =>
        await SaveAndCloseAsync(preferences with { DismissedVersion = release.Manifest.Version });

    private async Task SaveAndCloseAsync(UpdatePreferences decision)
    {
        try
        {
            var current = await UpdatePreferences.LoadAsync(VortexPaths.LocalState);
            await (current with { SnoozedUntil = decision.SnoozedUntil, DismissedVersion = decision.DismissedVersion })
                .SaveAsync(VortexPaths.LocalState);
            Close();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Feedback.Text = ex.Message; }
    }
}
