using System.Windows;
using Vortex.Presentation;

namespace Vortex.Setup;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs args)
    {
        base.OnStartup(args);
        var model = new SetupViewModel(args.Args.Contains("--backup"), args.Args.Contains("--import"), args.Args.Contains("--first-logon"));
        var window = new SetupWindow(model);
        MainWindow = window;
        window.Closed += (_, _) => Shutdown();
        window.Show();
        await SmokeCapture.RunIfRequestedAsync(args.Args, window, () => model.Busy, () => model.Initialized, Shutdown);
    }
}
