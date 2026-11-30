using System.Windows;
using Vortex.Core;
using Vortex.Presentation;
using Vortex.Windows;
using Vortex.Updater;

namespace Vortex.ControlCentre;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs args)
    {
        base.OnStartup(args);
        if (args.Args.Contains("--on-uninstall", StringComparer.Ordinal))
        {
            try
            {
                var preferences = await UpdatePreferences.LoadAsync(VortexPaths.LocalState);
                if (preferences.Scheduled)
                {
                    WindowsDesktop.ConfigureUpdateTask(false, Environment.ProcessPath!);
                    await (preferences with { Scheduled = false, Alerts = false }).SaveAsync(VortexPaths.LocalState);
                }
                Shutdown();
            }
            catch { Shutdown(1); }
            return;
        }
        if (args.Args.Contains("--scheduled-update", StringComparer.Ordinal))
        {
            await ScheduledUpdateAsync();
            Shutdown();
            return;
        }
        var portablePackage = System.IO.File.Exists(System.IO.Path.Combine(VortexPaths.Installation, "portable.mode"));
        var model = new ControlViewModel(portablePackage || args.Args.Contains("--portable", StringComparer.Ordinal));
        var window = new MainWindow(model);
        MainWindow = window;
        window.Closed += (_, _) => Shutdown();
        window.Show();
        await SmokeCapture.RunIfRequestedAsync(args.Args, window, () => model.Busy, () => model.Initialized, Shutdown, () =>
        {
            if (args.Args.Contains("--capture-optimisation"))
                model.SelectedPage = model.Navigation.Single(item => item.Label == "Optimisation");
        });
    }

    private static async Task ScheduledUpdateAsync()
    {
        try
        {
            var preferences = await UpdatePreferences.LoadAsync(VortexPaths.LocalState);
            if (!preferences.Scheduled) return;
            using var updates = await UpdateUi.OpenAsync();
            if (updates is null) return;
            var release = await updates.CheckAsync(preferences.Channel, VortexPaths.Version);
            if (release is null || !preferences.ShouldAlert(release.Manifest.Version, DateTimeOffset.Now, WindowsDesktop.BusyFullscreen)) return;
            var alert = new UpdateWindow(updates, release, preferences);
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            alert.Closed += (_, _) => closed.TrySetResult();
            alert.Show();
            await closed.Task;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Scheduled checks are silent. A manual check exposes release or network errors.
        }
    }
}
