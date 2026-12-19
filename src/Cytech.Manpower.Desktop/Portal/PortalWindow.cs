using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cytech.Manpower.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Cytech.Manpower.Desktop;

public sealed partial class PortalWindow : Window
{
    private static readonly Brush Navy = new SolidColorBrush(Color.FromRgb(11, 38, 61));
    private static readonly Brush Orange = new SolidColorBrush(Color.FromRgb(236, 77, 28));
    private static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(244, 247, 251));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(82, 106, 128));
    private readonly WebView2 web = new();
    private readonly Grid root = new();
    private readonly StackPanel messagePanel = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 500 };
    private readonly TextBlock messageTitle = new() { FontSize = 25, FontWeight = FontWeights.Bold, Foreground = Navy, TextAlignment = TextAlignment.Center };
    private readonly TextBlock messageBody = new() { FontSize = 14, Foreground = Muted, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 20) };
    private readonly Button retry = new() { Content = "Try again", Padding = new Thickness(28, 12, 28, 12), Background = Orange, Foreground = Brushes.White, BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly SmokeMode smoke;
    private readonly bool popup;
    private readonly List<PortalWindow> children = new();
    private CoreWebView2Environment? environment;
    private bool initialized, initializing, closing, initialLoading = true;
    private string lastPortal = PortalPolicy.PortalUrl;
    private TaskCompletionSource<bool>? initialNavigation;
    private int externalBlocked;
    private string? smokeFolder;
    private bool allowPopupBlank;

    public PortalWindow(CoreWebView2Environment? shared = null, bool isPopup = false, SmokeMode smoke = SmokeMode.None, string? isolatedProfile = null)
    {
        this.smoke = smoke; popup = isPopup; environment = shared; smokeFolder = isolatedProfile;
        Title = "Cytech Manpower"; Icon = new BitmapImage(new Uri("pack://application:,,,/Assets/CytechManpower.ico"));
        Background = Bg; FontFamily = new FontFamily("Segoe UI"); Width = 1400; Height = 900; MinWidth = 760; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowState = isPopup ? WindowState.Normal : WindowState.Maximized;
        // WebView2 uses its own HWND. Hide it only during loading/error so it cannot obscure the native fallback panel.
        web.Visibility = Visibility.Hidden; root.Background = Bg; root.Children.Add(web);
        var logo = new Image { Width = 76, Height = 76, Source = new BitmapImage(new Uri("pack://application:,,,/Assets/cytechlogo.jpg")), Margin = new Thickness(0, 0, 0, 18), Stretch = Stretch.Uniform };
        messagePanel.Children.Add(logo); messagePanel.Children.Add(messageTitle); messagePanel.Children.Add(messageBody); messagePanel.Children.Add(retry);
        root.Children.Add(messagePanel); Content = root;
        retry.Click += async (_, _) => await OpenAsync();
        ShowMessage("Connecting to Cytech Manpower", "Opening your secure workforce workspace…", false);
        PreviewKeyDown += KeyShortcut;
        Closed += (_, _) => { closing = true; foreach (var child in children.ToArray()) child.Close(); web.Dispose(); };
    }

    private void ShowMessage(string heading, string detail, bool canRetry)
    {
        if (closing) return;
        messageTitle.Text = heading; messageBody.Text = detail; retry.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
        web.Visibility = Visibility.Hidden; messagePanel.Visibility = Visibility.Visible;
    }

    private void ShowPortal()
    {
        if (closing) return;
        messagePanel.Visibility = Visibility.Collapsed; web.Visibility = Visibility.Visible;
    }

    public async Task OpenAsync()
    {
        if (closing || initializing) return;
        if (initialized)
        {
            ShowMessage("Connecting to Cytech Manpower", "Reconnecting to the secure web portal…", false);
            initialLoading = true;
            web.CoreWebView2.Navigate(lastPortal);
            return;
        }
        try
        {
            await EnsureRuntimeAsync();
            await InitializeAsync();
            web.CoreWebView2.Navigate(PortalPolicy.PortalUrl);
        }
        catch (Exception ex)
        {
            if (closing) return;
            ShowMessage("Unable to start Cytech Manpower", "Install the Microsoft WebView2 Runtime if prompted, then retry. " + SafeError(ex), true);
        }
    }

    private static string SafeError(Exception ex) =>
        ex is WebView2RuntimeNotFoundException ? "Microsoft WebView2 Runtime is not installed." :
        ex is UnauthorizedAccessException ? "Windows denied access to a required application folder." :
        "Check the installation, internet connection, and Windows updates.";

    private async Task EnsureRuntimeAsync()
    {
        try { _ = CoreWebView2Environment.GetAvailableBrowserVersionString(); return; }
        catch (WebView2RuntimeNotFoundException) { }
        if (smoke != SmokeMode.None) throw new InvalidOperationException("WebView2 Runtime is required on the test machine.");
        var installer = Path.Combine(AppContext.BaseDirectory, "MicrosoftEdgeWebview2Setup.exe");
        if (!File.Exists(installer))
            throw new WebView2RuntimeNotFoundException();
        if (MessageBox.Show(this, "This computer needs the official Microsoft WebView2 Runtime. Install it now?", Title,
            MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes)
            throw new WebView2RuntimeNotFoundException();
        ShowMessage("Installing WebView2 Runtime", "Microsoft's installer will prepare the secure Windows web component.", false);
        using var process = Process.Start(new ProcessStartInfo(installer, "/silent /install") { UseShellExecute = true });
        if (process == null) throw new InvalidOperationException("Microsoft Runtime installer could not be opened.");
        await process.WaitForExitAsync();
        _ = CoreWebView2Environment.GetAvailableBrowserVersionString();
    }

    public async Task InitializeAsync()
    {
        if (initialized) return;
        if (initializing) throw new InvalidOperationException("The desktop portal is already initializing.");
        initializing = true;
        try
        {
            if (environment == null)
            {
                var profile = smoke == SmokeMode.None
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cytech", "Manpower", "WebView2")
                    : smokeFolder ??= Path.Combine(Path.GetTempPath(), "CytechManpowerSmoke", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(profile);
                environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profile);
            }
            await web.EnsureCoreWebView2Async(environment);
            var core = web.CoreWebView2;
            var settings = core.Settings;
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = true;
            settings.AreBrowserAcceleratorKeysEnabled = true;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.IsWebMessageEnabled = false;
            settings.AreHostObjectsAllowed = false;
            settings.IsStatusBarEnabled = false;
            web.ZoomFactor = 1.0;
            core.NavigationStarting += NavigationStarting;
            core.NavigationCompleted += NavigationCompleted;
            core.NewWindowRequested += NewWindowRequested;
            core.WindowCloseRequested += (_, _) => { if (popup && !closing) Close(); };
            core.DownloadStarting += DownloadStarting;
            core.DocumentTitleChanged += (_, _) =>
            {
                if (PortalPolicy.IsPortal(core.Source) && !string.IsNullOrWhiteSpace(core.DocumentTitle))
                    Title = "Cytech Manpower — " + core.DocumentTitle;
            };
            core.ServerCertificateErrorDetected += (_, e) => e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
            // No native bridge or credential handling. Cookies, anti-forgery, permissions, form uploads and all UI remain server-owned.
            core.PermissionRequested += (_, e) =>
            {
                if (!PortalPolicy.IsPortal(e.Uri)) e.State = CoreWebView2PermissionState.Deny;
            };
            core.ProcessFailed += (_, _) =>
            {
                if (!closing) ShowMessage("Cytech Manpower was interrupted", "Close and reopen the application if retry does not reconnect.", true);
            };
            if (smoke == SmokeMode.Fixture) InstallFixture(core);
            initialized = true;
        }
        finally { initializing = false; }
    }

    private void NavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (PortalPolicy.IsPortal(e.Uri))
        {
            lastPortal = e.Uri;
            return;
        }
        if (PortalPolicy.IsSupportedDocumentNavigation(e.Uri)) return;
        if (allowPopupBlank && string.Equals(e.Uri, "about:blank", StringComparison.OrdinalIgnoreCase)) return;
        e.Cancel = true; externalBlocked++;
        if (e.IsUserInitiated && PortalPolicy.IsSafeExternal(e.Uri) && smoke == SmokeMode.None)
            OpenExternal(e.Uri);
    }

    private void NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (closing) return;
        if (e.IsSuccess)
        {
            // Do not insert, modify, or restyle portal HTML. It is the actual web interface.
            initialLoading = false; ShowPortal(); initialNavigation?.TrySetResult(true);
        }
        else if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
        {
            initialNavigation?.TrySetException(new InvalidOperationException("Portal navigation failed: " + e.WebErrorStatus));
            ShowMessage("Cannot connect to Cytech Manpower",
                "Check your internet connection or the Cytech server. Retry to open your original workspace. (" + e.WebErrorStatus + ")", true);
        }
    }

    private void OpenExternal(string uri)
    {
        if (!PortalPolicy.IsSafeExternal(uri)) return;
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch { MessageBox.Show(this, "The external website could not be opened.", Title); }
    }

    private async void NewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        var defer = e.GetDeferral();
        PortalWindow? child = null;
        try
        {
            if (!PortalPolicy.IsInternalPopup(e.Uri) && !PortalPolicy.IsSupportedDocumentNavigation(e.Uri))
            {
                e.Handled = true;
                if (e.IsUserInitiated && smoke == SmokeMode.None && PortalPolicy.IsSafeExternal(e.Uri)) OpenExternal(e.Uri);
                return;
            }
            // New reports and private attachment previews have their own window and the same WebView2 profile.
            child = new PortalWindow(environment, true, smoke, smokeFolder) { Owner = this, allowPopupBlank = true };
            children.Add(child);
            child.Closed += (_, _) => children.Remove(child);
            child.Show();
            await child.InitializeAsync();
            e.NewWindow = child.web.CoreWebView2; e.Handled = true;
            child.ShowPortal(); child.initialLoading = false;
        }
        catch
        {
            e.Handled = true;
            child?.Close();
            if (smoke == SmokeMode.None) MessageBox.Show(this, "The related report could not open. Refresh the portal and try again.", Title);
        }
        finally { defer.Complete(); }
    }

    private void DownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        // Preserve WebView2's built-in secure download UI and let the user choose the path.
        // No automatic opening, no rewriting of the server's file content.
        e.Handled = false;
    }

    private void KeyShortcut(object sender, KeyEventArgs e)
    {
        if (!initialized) return;
        var core = web.CoreWebView2;
        if (e.Key == Key.F5 || (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.R)) { core.Reload(); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.P) { core.ShowPrintUI(); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey == Key.Left && core.CanGoBack) { core.GoBack(); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey == Key.Right && core.CanGoForward) { core.GoForward(); e.Handled = true; }
        else if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.H) { core.Navigate(PortalPolicy.PortalUrl); e.Handled = true; }
    }
}
