using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vortex.Core;

namespace Vortex.Presentation;

public abstract class ViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Changed([CallerMemberName] string property = "") =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    protected void Set<T>(ref T field, T value, [CallerMemberName] string property = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Changed(property);
    }
}

public sealed class UiCommand(Func<Task> action, Func<bool>? allowed = null) : ICommand
{
    private bool executing;
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => !executing && (allowed?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter)) return;
        executing = true;
        CommandManager.InvalidateRequerySuggested();
        try { await action(); }
        finally
        {
            executing = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }
}

public sealed record ActionItem(string Title, ICommand Command);
public sealed record NavItem(string Label, string Icon);

public sealed class DisplayRow : ViewModel
{
    private bool selected;
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Status { get; init; } = "";
    public bool Selectable { get; init; }
    public bool Selected { get => selected; set => Set(ref selected, value); }
    public string Id { get; init; } = "";
    public string ActionLabel { get; init; } = "";
    public ICommand? Action { get; init; }
    public bool HasAction => Action is not null;
}

public sealed class MetricCard(string name) : ViewModel
{
    private string value = "—";
    private double level;
    public string Name { get; } = name;
    public string Value { get => value; set => Set(ref this.value, value); }
    public double Level { get => level; set => Set(ref level, value); }
}

public static class DesktopUi
{
    public static ImageSource? Brand(string relative)
    {
        var path = System.IO.Path.Combine(VortexPaths.Installation, relative);
        if (!System.IO.File.Exists(path)) return null;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(path);
        image.EndInit();
        image.Freeze();
        return image;
    }

    public static string Bytes(long bytes) => bytes >= (1L << 30) ? $"{bytes / (double)(1L << 30):N1} GB"
        : bytes >= (1L << 20) ? $"{bytes / (double)(1L << 20):N1} MB"
        : bytes >= 1024 ? $"{bytes / 1024.0:N1} KB" : $"{bytes:N0} B";

    public static bool Confirm(string text, string title = "VORTEX OS") =>
        MessageBox.Show(text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    public static string? PickFolder(string title)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = title };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }
}
