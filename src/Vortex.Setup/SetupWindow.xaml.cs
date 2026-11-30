using System.Windows;

namespace Vortex.Setup;

public partial class SetupWindow : Window
{
    public SetupWindow(SetupViewModel model)
    {
        InitializeComponent();
        DataContext = model;
        Loaded += async (_, _) => await model.InitializeAsync();
        Closing += (_, args) =>
        {
            if (!model.Busy) return;
            args.Cancel = true;
            model.Cancel();
        };
    }
}
