using System.Windows;

namespace Cytech.Manpower.Desktop;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var window = new MainWindow();
        if (args.Contains("--smoke-ui"))
            window.Loaded += (_, _) => app.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                new Action(() => app.Shutdown(0)));
        app.Run(window);
    }
}
