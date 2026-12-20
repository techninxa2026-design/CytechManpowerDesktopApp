using System.Runtime.InteropServices;
using System.Windows;
using Cytech.Manpower.Core;

namespace Cytech.Manpower.Desktop;

public static class Program
{
    // Must match the installer's Start menu and desktop shortcut AppUserModelID.
    internal const string AppUserModelId = "CytechEngineering.Manpower";

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    [STAThread]
    public static int Main(string[] args)
    {
        Marshal.ThrowExceptionForHR(SetCurrentProcessExplicitAppUserModelID(AppUserModelId));
        var application = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var smoke = args.Contains("--smoke-fixture") ? SmokeMode.Fixture : args.Contains("--smoke-live") ? SmokeMode.Live : SmokeMode.None;
        var window = new PortalWindow(smoke: smoke);
        if (smoke != SmokeMode.None)
        {
            window.Loaded += async (_, _) =>
            {
                var code = 0;
                try
                {
                    await window.InitializeAsync();
                    await window.RunSmokeAsync();
                    System.IO.File.WriteAllText("desktop-smoke-result.txt", smoke + " PASS");
                }
                catch (Exception e)
                {
                    System.IO.File.WriteAllText("desktop-smoke-error.txt", e.ToString());
                    code = 1;
                }
                application.Shutdown(code);
            };
        }
        else window.Loaded += async (_, _) => await window.OpenAsync();
        return application.Run(window);
    }
}

public enum SmokeMode { None, Fixture, Live }
