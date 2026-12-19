using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Cytech.Manpower.Core;

namespace Cytech.Manpower.Desktop;

public sealed partial class MainWindow : Window
{
    private readonly ApiClient api;
    private readonly Workspace state = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(25) };
    private StackPanel body = new();
    private StackPanel nav = new();
    private TextBlock status = Ui.Text(" ", 12, Ui.Muted);
    private TextBlock title = Ui.Text("", 25, Ui.Ink, true);
    private TextBlock alerts = Ui.Text("", 12, Ui.White, true);
    private string page = "Overview", groupId = "", teamId = "", roomTab = "Chat";
    private bool busy, polling, shell;
    private Func<Task>? pollPage;
    private string signature = "";
    private readonly string[] roles = ["member", "supervisor", "engineer"];
    public MainWindow(ApiClient? client = null)
    {
        api = client ?? new ApiClient();
        Title = "Cytech Manpower"; Width = Math.Min(1400, SystemParameters.WorkArea.Width); Height = Math.Min(900, SystemParameters.WorkArea.Height); MinWidth = 940; MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Ui.Paper; FontFamily = new FontFamily("Segoe UI"); FontSize = 14;
        timer.Tick += async (_, _) => await PollAsync();
        Closed += (_, _) => { timer.Stop(); api.Dispose(); };
        LoginScreen();
    }
    private Button Act(string label, Func<Task> action, bool primary = false, bool danger = false) =>
        Ui.Button(label, () => Run(action), primary, danger);
    private async void Run(Func<Task> action)
    {
        if (busy || polling) { status.Text = "Sync in progress. Please try again in a moment."; return; }
        busy = true; status.Text = "Working…"; Cursor = System.Windows.Input.Cursors.Wait;
        try { await action(); status.Text = "Ready • connected to Cytech"; }
        catch (ApiException ex)
        {
            if (ex.Status == HttpStatusCode.Unauthorized && shell)
            { api.ClearSession(); LoginScreen(); }
            status.Text = ex.Message;
            MessageBox.Show(this, ex.Message, "Cytech Manpower", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (HttpRequestException)
        {
            status.Text = "Connection unavailable";
            MessageBox.Show(this, "Unable to reach Cytech. Check your internet connection and refresh before retrying a write.", Title,
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (OperationCanceledException)
        {
            status.Text = "Request timed out";
            MessageBox.Show(this, "Request timed out. Refresh to check whether the server saved your changes before retrying.", Title);
        }
        catch (Exception ex)
        {
            status.Text = "Action not completed";
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { busy = false; Cursor = System.Windows.Input.Cursors.Arrow; }
    }
    private void LoginScreen()
    {
        timer.Stop(); shell = false; pollPage = null; state.Update(default); signature = ""; pendingStock.Clear();
        page = "Overview"; groupId = teamId = ""; roomTab = "Chat";
        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
        var left = new Border { Background = Ui.Dark, Padding = new Thickness(56) };
        var brand = Ui.Stack(Ui.Text("CYTECH", 32, Ui.White, true), Ui.Text("ENGINEERING  /  OPERATIONS", 13, Ui.Brush("#9DD7D2"), true));
        Ui.Space(brand, 80); brand.Children.Add(Ui.Text("Your workforce.\nOne connected workspace.", 40, Ui.White, true));
        Ui.Space(brand, 22); brand.Children.Add(Ui.Text("Coordinate teams, site records, approvals and workforce accounts from your Windows desktop.", 18, Ui.Brush("#BFD5D8")));
        Ui.Space(brand, 38); brand.Children.Add(Ui.Text("Shared with Cytech web and Android", 14, Ui.Brush("#9DD7D2"), true));
        left.Child = brand; root.Children.Add(left);
        var username = Ui.Input(); var password = Ui.Password();
        status = Ui.Text("Connect using your existing Manpower account.", 13, Ui.Muted);
        var form = Ui.Stack(Ui.Text("Welcome back", 32, Ui.Ink, true), Ui.Text("Sign in to Cytech Manpower", 16, Ui.Muted));
        Ui.Space(form, 24);
        form.Children.Add(Ui.Text("Username", 13, Ui.Ink, true)); form.Children.Add(username); Ui.Space(form);
        form.Children.Add(Ui.Text("Password", 13, Ui.Ink, true)); form.Children.Add(password); Ui.Space(form, 18);
        var signIn = Act("Sign in", async () =>
        {
            var pw = password.Password; password.Clear();
            if (pw.Length == 0) throw new InvalidOperationException("Enter your password.");
            await api.LoginAsync(Ui.Req(username.Text, "username"), pw);
            try { await RefreshData(); BuildShell(); await RenderPage(); }
            catch { api.ClearSession(); LoginScreen(); throw; }
        }, true);
        signIn.IsDefault = true; form.Children.Add(signIn);
        form.Children.Add(Act("Create a worker account", Register));
        Ui.Space(form); form.Children.Add(status);
        Ui.Space(form, 26); form.Children.Add(Ui.Text("Production: cytechbd.com • Secure HTTPS • Windows", 12, Ui.Muted));
        var panel = new Border { MaxWidth = 440, Padding = new Thickness(28), VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch, Child = form, Margin = new Thickness(32) };
        Grid.SetColumn(panel, 1); root.Children.Add(panel); Content = root;
    }
    private async Task Register()
    {
        var f = new FormDialog(this, "Create account", "Choose a requested role. An administrator must assign access.", "Register");
        var name = f.TextField("Full name"); var user = f.TextField("Username"); var pass = f.Field("Password (at least 8 characters)", Ui.Password());
        var role = f.ChoiceField("Requested role", Ui.Choices(roles));
        if (!f.Confirm(() => pass.Password.Length < 8 ? "Password must contain at least eight characters." : null)) return;
        var result = await api.RegisterAsync(Ui.Req(name.Text, "name"), Ui.Req(user.Text, "username"), pass.Password, role.Value());
        pass.Clear(); MessageBox.Show(this, result.S("message", "Account created. Wait for your assignment."), Title);
    }
    private async Task RefreshData()
    {
        state.Update(await api.GetAsync("bootstrap"));
        if (!state.User.Exists() || state.UserId == "") throw new InvalidOperationException("Incomplete account data received.");
        if (shell && signature != NavSignature()) BuildNav();
    }
    private string NavSignature() => $"{state.Admin}:{state.CanSchedule}:{state.HasEngineer}";
    private void BuildShell()
    {
        shell = true;
        alerts = Ui.Text("Notifications", 12, Ui.White, true);
        var frame = new Grid();
        frame.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(242) });
        frame.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var sidebar = new DockPanel { Background = Ui.Dark, LastChildFill = true };
        var brand = Ui.Stack(Ui.Text("CYTECH", 24, Ui.White, true), Ui.Text("MANPOWER", 12, Ui.Brush("#99D9D2"), true));
        brand.Margin = new Thickness(22, 24, 18, 18); DockPanel.SetDock(brand, Dock.Top); sidebar.Children.Add(brand);
        var bottom = Ui.Stack(alerts, Ui.Button("Sign out", () => Run(async () =>
        {
            try { await api.LogoutAsync(); } finally { api.ClearSession(); LoginScreen(); }
        })));
        bottom.Margin = new Thickness(18); DockPanel.SetDock(bottom, Dock.Bottom); sidebar.Children.Add(bottom);
        nav = new StackPanel { Margin = new Thickness(12, 0, 12, 0) };
        sidebar.Children.Add(new ScrollViewer { Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        frame.Children.Add(sidebar); BuildNav();
        var right = new DockPanel();
        var header = new DockPanel { Background = Ui.White, Margin = new Thickness(0, 0, 0, 1), LastChildFill = true };
        var rightHeader = Ui.Row(Ui.Text(state.User.S("name") + "  •  " + (state.Admin ? "Admin" : state.User.S("requestedRole")), 13, Ui.Muted),
            Act("Refresh", Reload));
        rightHeader.Margin = new Thickness(12, 14, 20, 10); DockPanel.SetDock(rightHeader, Dock.Right); header.Children.Add(rightHeader);
        title = Ui.Text(page, 25, Ui.Ink, true); title.Margin = new Thickness(24, 12, 10, 12); header.Children.Add(title);
        DockPanel.SetDock(header, Dock.Top); right.Children.Add(header);
        status = Ui.Text("Connected to cytechbd.com", 12, Ui.Muted);
        var footer = new Border { Background = Ui.White, Padding = new Thickness(22, 8, 22, 8), Child = status };
        DockPanel.SetDock(footer, Dock.Bottom); right.Children.Add(footer);
        body = new StackPanel { Margin = new Thickness(26, 22, 26, 26) };
        right.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        Grid.SetColumn(right, 1); frame.Children.Add(right); Content = frame; timer.Start();
    }
    private void BuildNav()
    {
        signature = NavSignature(); nav.Children.Clear();
        void Section(string label)
        {
            var t = Ui.Text(label, 11, Ui.Brush("#9EC3C9"), true); t.Margin = new Thickness(9, 14, 0, 6); nav.Children.Add(t);
        }
        void Item(string label)
        {
            var b = Ui.Button(label, () => Run(async () => { page = label; BuildNav(); await RenderPage(); }));
            b.Background = page == label ? Ui.Accent : Ui.Dark; b.Foreground = Ui.White; b.BorderThickness = new Thickness(0);
            b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 1, 0, 2); nav.Children.Add(b);
        }
        Section("WORKSPACE"); Item("Overview"); Item("Groups & teams"); Item("Public notices"); Item("Appeals");
        if (state.CanSchedule) { Item("Worker availability"); Item("Permanent workers"); }
        if (state.HasEngineer) Item("Engineering approvals");
        Item("Notifications");
        if (state.Admin)
        {
            Section("ADMINISTRATION"); Item("Users & roles"); Item("Teams"); Item("Worker rates");
            Item("Attendance records"); Item("Payroll");
            Section("INVENTORY"); Item("Stock overview"); Item("Item register"); Item("Suppliers");
        }
        Section("ACCOUNT"); Item("Profile");
    }
    private async Task PollAsync()
    {
        if (!shell || !api.SignedIn || busy || polling) return;
        polling = true;
        try
        {
            var result = await api.GetAsync("notifications?unreadOnly=true&take=1");
            alerts.Text = $"Notifications: {result.D("unreadCount"):0} unread";
            if (pollPage is not null) await pollPage();
        }
        catch (ApiException ex) when (ex.Status == HttpStatusCode.Unauthorized) { api.ClearSession(); LoginScreen(); }
        catch { status.Text = "Background sync paused • refresh to retry"; }
        finally { polling = false; }
    }
    private async Task Reload()
    {
        await RefreshData();
        await RenderPage();
    }
    private async Task Change(Func<Task> action, bool reload = true)
    {
        await action();
        if (reload) await Reload();
    }
    private async Task RenderPage()
    {
        pollPage = null; body.Children.Clear(); title.Text = page;
        if (!state.Admin && page is ("Users & roles" or "Teams" or "Worker rates" or "Attendance records" or "Payroll" or "Stock overview" or "Item register" or "Suppliers"))
        { page = "Overview"; BuildNav(); title.Text = page; }
        switch (page)
        {
            case "Overview": Overview(); break;
            case "Groups & teams": await GroupsPage(); break;
            case "Public notices": Notices(); break;
            case "Appeals": await Appeals(); break;
            case "Worker availability": await Availability(); break;
            case "Permanent workers": await PermanentWorkers(); break;
            case "Engineering approvals": Approvals(); break;
            case "Notifications": await Notifications(); break;
            case "Users & roles": await UsersPage(); break;
            case "Teams": TeamsPage(); break;
            case "Worker rates": await Rates(); break;
            case "Attendance records": AttendanceRecords(); break;
            case "Payroll": await Payroll(); break;
            case "Stock overview": await InventoryOverview(); break;
            case "Item register": await InventoryItems(); break;
            case "Suppliers": await Suppliers(); break;
            case "Profile": Profile(); break;
        }
    }
    private void Section(string heading, string description = "")
    {
        body.Children.Add(Ui.Text(heading, 22, Ui.Ink, true));
        if (description != "") { var t = Ui.Text(description, 13, Ui.Muted); t.Margin = new Thickness(0, 5, 0, 8); body.Children.Add(t); }
        Ui.Space(body, 6);
    }
    private void Card(params UIElement[] items) => body.Children.Add(Ui.Card(Ui.Stack(items)));
    private static RowData Row(JsonElement item, params string[] cells) => new(item, cells);
    private TableView Table(string[] columns, IEnumerable<RowData> rows, double height = 330) => new(columns, rows, height);
    private bool Confirm(string text) => MessageBox.Show(this, text, "Confirm action", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    private Choice[] WorkerChoices(IEnumerable<string>? ids = null)
    {
        var set = ids?.ToHashSet();
        return state.People.Where(p => p.B("isActive") && !p.B("isDeleted") && !p.B("isAdmin") && (set is null || set.Contains(p.S("id"))))
            .OrderBy(p => p.S("name")).Select(p => new Choice(p.S("id"), $"{p.S("name")} · {p.S("requestedRole")}")).ToArray();
    }
    private Choice[] TeamChoices() => state.Teams.Select(t => new Choice(t.S("id"), t.S("name"))).ToArray();
    private Choice[] GroupChoices() => state.Groups.Select(g => new Choice(g.S("id"), g.S("name"))).ToArray();
    private void Overview()
    {
        Section($"Welcome, {state.User.S("name")}", "Your assigned workforce, workspaces and operational activity.");
        var metrics = new WrapPanel();
        foreach (var (label, value) in new[] { ("Visible groups", state.Groups.Length), ("Teams", state.Teams.Length),
                     ("Attendance reports", state.Data.A("attendance").Length), ("Work events", state.Data.A("workEvents").Length) })
        {
            var metric = Ui.Card(Ui.Stack(Ui.Text(label, 13, Ui.Muted), Ui.Text(value.ToString(), 31, Ui.Accent, true)));
            metric.Width = 205; metric.Margin = new Thickness(0, 0, 12, 12); metrics.Children.Add(metric);
        }
        body.Children.Add(metrics);
        var shortcuts = Ui.Row(Act("Open workspaces", () => Go("Groups & teams"), true), Act("Public notices", () => Go("Public notices")),
            Act("Notifications", () => Go("Notifications")), Act("Appeals", () => Go("Appeals")));
        Card(shortcuts);
        Section("Recent work notices");
        var notices = state.Data.A("workNotices").Take(10);
        Card(Table(["Company", "Site", "Date", "Reporting time"], notices.Select(n => Row(n, n.S("company"), n.S("location"), n.S("date"), n.S("reportingTime"))), 260));
        Section("Recent work events");
        Card(Table(["Title", "Group", "Team", "Start", "Planned end"], state.Data.A("workEvents").Take(10)
            .Select(e => Row(e, e.S("title"), state.GroupName(e.S("groupId")), state.TeamName(e.S("teamId")), e.S("startDate"), e.S("endDate", "Open"))), 235));
    }
    private async Task Go(string destination)
    { page = destination; BuildNav(); await RenderPage(); }
    private void Profile()
    {
        var u = state.User;
        Section("My account", "Account rights are managed by Cytech and scoped to assigned teams.");
        Card(Ui.Text(u.S("name"), 25, Ui.Ink, true), Ui.Text("Username: " + u.S("username")),
            Ui.Text("Requested role: " + u.S("requestedRole")), Ui.Text("Global administrator: " + (state.Admin ? "Yes" : "No")),
            Ui.Text("Use your Manpower account on web, Android or desktop. Desktop sessions are held in memory only.", 13, Ui.Muted));
        Section("Assigned groups");
        Card(Table(["Group", "Role"], state.Groups.SelectMany(g => g.A("members").Where(m => m.S("personId") == state.UserId)
            .Select(m => Row(g, g.S("name"), state.Admin ? "admin" : m.S("role"))))));
        Card(Ui.Text("Corporate administration (including granting global Manpower Admin) remains available in the existing web portal.", 13, Ui.Muted),
            Ui.Button("Open web portal", () => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://cytechbd.com/manpower") { UseShellExecute = true })));
    }
}
