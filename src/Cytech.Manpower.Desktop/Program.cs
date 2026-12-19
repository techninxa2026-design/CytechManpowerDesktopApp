using System.Windows;
using Cytech.Manpower.Core;

namespace Cytech.Manpower.Desktop;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var smoke = args.Contains("--smoke-ui");
        var window = smoke ? new MainWindow(new ApiClient(new DesktopSmokeHandler(), new Uri("https://test.example/api/v1/manpower/"))) : new MainWindow();
        if (smoke)
            window.Loaded += async (_, _) =>
            {
                try { await window.SmokeAllPages(); app.Shutdown(0); }
                catch (Exception ex)
                {
                    System.IO.File.WriteAllText("desktop-smoke-error.txt", ex.ToString());
                    app.Shutdown(1);
                }
            };
        return app.Run(window);
    }
}
