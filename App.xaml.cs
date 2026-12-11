using System.Windows;

namespace Ehh;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Ehh", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        _ = Task.Run(() => ElementInspector.Instance.WarmUp());
        base.OnStartup(e);
    }
}
