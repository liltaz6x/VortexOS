using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace Vortex.ControlCentre;

public partial class MainWindow : Window
{
    private readonly ControlViewModel model;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };

    public MainWindow(ControlViewModel model)
    {
        this.model = model;
        InitializeComponent();
        DataContext = model;
        timer.Tick += (_, _) => model.SampleMetrics();
        Loaded += async (_, _) =>
        {
            await model.InitializeAsync();
            UpdateMonitoring();
        };
        IsVisibleChanged += (_, _) => UpdateMonitoring();
        StateChanged += (_, _) => UpdateMonitoring();
        Closing += OnClosing;
        Closed += (_, _) => { timer.Stop(); model.Dispose(); };
    }

    private void NavigationChanged(object sender, SelectionChangedEventArgs args)
    {
        if (IsLoaded && IsVisible && WindowState != WindowState.Minimized && SystemParameters.ClientAreaAnimation)
            PageBody.BeginAnimation(OpacityProperty, new DoubleAnimation(.92, 1, TimeSpan.FromMilliseconds(130)));
    }

    private void UpdateMonitoring()
    {
        timer.Stop();
        model.ResetMetrics();
        if (IsLoaded && IsVisible && WindowState != WindowState.Minimized)
        {
            model.SampleMetrics();
            timer.Start();
        }
    }

    private void OnClosing(object? sender, CancelEventArgs args)
    {
        if (model.Busy)
        {
            args.Cancel = true;
            model.RequestCancellation();
        }
    }
}
