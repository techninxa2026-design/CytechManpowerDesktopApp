using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Cytech.Manpower.Core;
using Microsoft.Win32;

namespace Cytech.Manpower.Desktop;

public sealed partial class MainWindow
{
    private async Task UsersPage()
    {
        Section("Users & roles", "Create, activate, update and assign workforce accounts. Requested roles never grant permissions by themselves.");
        var data = await api.GetAsync("users");
        var list = Table(["Name", "Username", "Requested role", "Account status", "Hourly rate", "Groups"],
            data.A("users").Select(u => Row(u, u.S("name"), u.S("username"), u.B("isManpowerAdmin") ? "Global admin" : u.S("requestedRole"),
                u.B("isDeleted") ? "Removed" : u.B("isActive") ? "Active" : "Inactive",
                u.P("hourlyRate").Exists() ? Json.Money(u.D("hourlyRate")) : "Not set",
                string.Join(", ", u.A("assignments").Select(a => a.S("group") + " (" + a.S("role") + ")")))));
        Card(Ui.Row(Act("Create worker", () => UserEditor(default), true), Act("Edit account / reset password", () => UserEditor(list.RequireSelection())),
            Act("Assign legacy group", () => AssignUser(list.RequireSelection())), Act("Delete account permanently", () => DeleteUser(list.RequireSelection()), danger: true)), list);
        Card(Ui.Text("Global Manpower administrator grants remain a corporate-admin web operation. For team-linked groups, edit the worker's team membership instead of assigning individual group roles.", 13, Ui.Muted));
    }
    private async Task UserEditor(JsonElement user)
    {
        if (user.B("isDeleted")) throw new InvalidOperationException("This legacy removed account can only be deleted.");
        if (user.B("isManpowerAdmin") && user.S("id") != state.UserId)
            throw new InvalidOperationException("Another global administrator's account is protected.");
        var f = new FormDialog(this, user.Exists() ? "Manage account" : "Create worker", "Passwords are reset only; existing passwords are never displayed.");
        var name = f.TextField("Full name", user.S("name")); var username = f.TextField("Username", user.S("username"));
        var role = f.ChoiceField("Requested role", Ui.Choices(roles), user.S("requestedRole", "member"));
        var rate = f.TextField("Hourly rate (BDT, optional)", user.S("hourlyRate"));
        var password = f.Field(user.Exists() ? "New password (leave blank to retain)" : "Initial password", Ui.Password());
        var active = f.Field("Active account", new CheckBox { IsChecked = !user.Exists() || user.B("isActive"), IsEnabled = user.Exists() && user.S("id") != state.UserId });
        if (!f.Confirm(() => !user.Exists() && password.Password.Length < 8 || password.Password.Length is > 0 and < 8
                      ? "Password must be at least 8 characters." : null)) return;
        decimal? hourlyRate = rate.Text.Trim() == "" ? null : Ui.Number(rate.Text, "hourly rate");
        var body = new { name = Ui.Req(name.Text, "name"), username = Ui.Req(username.Text, "username"), requestedRole = role.Value(),
            hourlyRate, password = password.Password.Length == 0 ? null : password.Password, active = active.IsChecked == true };
        password.Clear();
        await Change(() => api.PostAsync(user.Exists() ? $"users/{user.S("id")}/manage" : "workers", body));
    }
    private async Task AssignUser(JsonElement user)
    {
        var f = new FormDialog(this, "Assign worker", "Individual assignment is only valid in a group without team links. For modern workspaces, manage Teams and link the Team to a Group.");
        var team = f.ChoiceField("Team", TeamChoices(), blank: true);
        var group = f.ChoiceField("Legacy group", state.Groups.Where(g => g.A("teamAssignments").Length == 0).Select(g => new Choice(g.S("id"), g.S("name"))), blank: true);
        var role = f.ChoiceField("Effective role", Ui.Choices(roles), user.S("requestedRole"));
        if (f.Confirm(() => team.Value() == "" || group.Value() == "" ? "Select a team and legacy group." : null))
            await Change(() => api.PostAsync($"users/{user.S("id")}/assign", new { teamId = team.Value(), groupId = group.Value(), role = role.Value() }));
    }
    private async Task DeleteUser(JsonElement user)
    {
        if (user.B("isManpowerAdmin")) throw new InvalidOperationException("Admin accounts cannot be deleted.");
        var f = new FormDialog(this, "Permanently delete worker", "This deletes the worker account and revokes access. Historical official attendance and payroll remain.");
        var confirm = f.TextField("Type username: " + user.S("username"));
        if (f.Confirm(() => confirm.Text == user.S("username") ? null : "Username must match exactly."))
            await Change(() => api.DeleteAsync($"users/{user.S("id")}"));
    }
    private void TeamsPage()
    {
        Section("Team management", "Maintain team membership and permanent workers owned by a responsible engineer.");
        var list = Table(["Team", "Description", "Members", "Permanent workers", "Responsible engineer"],
            state.Teams.Select(t => Row(t, t.S("name"), t.S("description"), t.Ids("memberIds").Length.ToString(),
                t.Ids("permanentMemberIds").Length.ToString(), state.Name(t.S("permanentEngineerId")))));
        Card(Ui.Row(Act("Create team", () => TeamEditor(default), true), Act("Edit team / membership", () => TeamEditor(list.RequireSelection())),
            Act("Delete team permanently", async () =>
            {
                var selected = list.RequireSelection();
                if (Confirm($"Delete {selected.S("name")} and its Team workspace history permanently? This affects linked attendance and payroll."))
                    await Change(() => api.DeleteAsync($"teams/{selected.S("id")}"));
            }, danger: true)), list);
    }
    private async Task TeamEditor(JsonElement team)
    {
        var f = new FormDialog(this, team.Exists() ? "Edit team" : "Create team", "Mark permanent workers only among selected members. Choose a responsible engineer from that roster.", "Save team", 720);
        var name = f.TextField("Name", team.S("name")); var desc = f.TextField("Description", team.S("description"), true);
        var members = f.Pick("Active members", WorkerChoices(), team.Ids("memberIds"));
        var permanent = f.Pick("Permanent members", WorkerChoices(), team.Ids("permanentMemberIds"));
        var engineer = f.ChoiceField("Responsible engineer (if any permanent members)", WorkerChoices(), team.S("permanentEngineerId"), true);
        if (!f.Confirm(() =>
        {
            if (permanent.Values.Except(members.Values).Any()) return "Permanent workers must also be selected as team members.";
            if (permanent.Values.Length > 0 && (!members.Values.Contains(engineer.Value()) || engineer.Value() == "" || permanent.Values.Contains(engineer.Value())))
                return "Select an eligible responsible engineer from the team, not as their own permanent worker.";
            return null;
        })) return;
        await Change(() => api.PostAsync("teams", new { id = Ui.Optional(team.S("id")), name = Ui.Req(name.Text, "name"), description = desc.Text,
            memberIds = members.Values, permanentMemberIds = permanent.Values,
            permanentEngineerId = permanent.Values.Length == 0 ? null : Ui.Optional(engineer.Value()) }));
    }
    private async Task Rates()
    {
        Section("Worker rates", "Current BDT hourly rates apply to future attendance. Reports retain their saved rate snapshots.");
        var result = await api.GetAsync("admin/worker-rates");
        var list = Table(["Worker", "Username", "Role", "Hourly rate", "Company", "Status"], result.A("workers")
            .Select(w => Row(w, w.S("name"), w.S("username"), w.S("role"), w.P("hourlyRate").Exists() ? Json.Money(w.D("hourlyRate")) : "Unset",
                w.S("company"), w.B("isActive") ? "Active" : "Inactive")));
        Card(Ui.Row(Act("Update rate", async () =>
        {
            var w = list.RequireSelection();
            var f = new FormDialog(this, "Update hourly rate", w.S("name"));
            var rate = f.TextField("Hourly rate (BDT)", w.S("hourlyRate"));
            if (f.Confirm()) await Change(() => api.PutAsync($"admin/worker-rates/{w.S("id")}", new { hourlyRate = Ui.Number(rate.Text, "hourly rate") }));
        }, true)), list);
    }
    private TableView AttendanceTable(IEnumerable<JsonElement> records) =>
        Table(["Date", "Group", "Team", "Permit", "Status", "Approvals"], records.OrderByDescending(r => r.S("date")).Select(r =>
            Row(r, r.S("date"), r.S("groupName"), state.TeamName(r.S("teamId")), r.P("permit").S("code"),
                r.B("isSuperseded") ? "Superseded" : "Current", r.P("approvals").ValueKind == JsonValueKind.Object ? r.P("approvals").EnumerateObject().Count().ToString() : "0")));
    private string[] ReportIds(JsonElement report)
        => report.P("hours").ValueKind == JsonValueKind.Object ? report.P("hours").EnumerateObject().Select(x => x.Name).ToArray() : [];
    private string[][] AttendanceRows(JsonElement report) =>
        ReportIds(report).Select(id =>
        {
            var present = report.P("present").B(id); var hours = report.P("hours").D(id);
            return new[] { state.Name(id), present ? "Present" : "Absent", hours.ToString("0.0", CultureInfo.InvariantCulture),
                Math.Min(hours, 8).ToString("0.0", CultureInfo.InvariantCulture), Math.Max(hours - 8, 0).ToString("0.0", CultureInfo.InvariantCulture),
                state.Admin && report.P("rateSnapshot").P(id).Exists() ? Json.Money(report.P("rateSnapshot").D(id)) : "—" };
        }).ToArray();
    private async Task ShowAttendance(JsonElement report)
    {
        var f = new FormDialog(this, "Attendance details", $"{report.S("date")} · {report.S("groupName")} · {state.TeamName(report.S("teamId"))} · PTW {report.P("permit").S("code")}", "Close", 880);
        var table = new TableView(["Worker", "Presence", "Hours", "Regular", "Overtime", "Rate snapshot"], AttendanceRows(report).Select(r => Row(report, r)), 300);
        f.Field("Recorded attendance", table);
        if (report.P("approvals").ValueKind == JsonValueKind.Object)
        {
            foreach (var a in report.P("approvals").EnumerateObject())
                f.Info("Approved: " + a.Value.S("engineerName") + " · " + Json.Timestamp(a.Value.S("approvedAt")));
        }
        f.Confirm();
        await Task.CompletedTask;
    }
    private async Task ApproveReport(JsonElement report)
    {
        if (report.B("isSuperseded") || report.S("authorId") == state.UserId || report.P("approvals").P(state.UserId).Exists())
            throw new InvalidOperationException("This report is not eligible for your approval.");
        if (Confirm("Confirm that you have reviewed the original Work Permit and all attendance entries. This records your individual engineer approval."))
            await Change(() => api.PostAsync($"attendance/{report.S("id")}/approve"));
    }
    private void Approvals()
    {
        Section("Engineering approvals", "Pending and completed assigned-team attendance. Superseded reports are never approved.");
        var allowed = state.Data.A("attendance").Where(r => state.Role(state.Group(r.S("groupId")), r.S("teamId")) == "engineer").ToArray();
        var pending = allowed.Where(r => !r.B("isSuperseded") && r.S("authorId") != state.UserId && !r.P("approvals").P(state.UserId).Exists());
        var list = AttendanceTable(pending);
        Card(Ui.Text("Pending review", 18, Ui.Ink, true), Ui.Row(Act("View report", () => ShowAttendance(list.RequireSelection())), Act("View permit", () => PreviewPermit(list.RequireSelection())), Act("Save permit", () => SavePermit(list.RequireSelection())),
            Act("Approve", () => ApproveReport(list.RequireSelection()), true)), list);
        var history = AttendanceTable(allowed.Where(r => r.P("approvals").P(state.UserId).Exists()));
        Card(Ui.Text("Approved history", 18, Ui.Ink, true), Ui.Row(Act("View report", () => ShowAttendance(history.RequireSelection())), Act("Save permit", () => SavePermit(history.RequireSelection()))), history);
    }
    private void AttendanceRecords()
    {
        Section("Attendance records", "Filter the attendance records available from the backend snapshot. Current and superseded records are distinguished.");
        var date = Ui.Date(); var allDates = new CheckBox { Content = "All loaded dates", IsChecked = true };
        var group = Ui.Combo([new Choice("", "All groups"), ..GroupChoices()]);
        var row = Ui.Row(allDates, date, group);
        var list = AttendanceTable(state.Data.A("attendance"));
        JsonElement[] Filter() => state.Data.A("attendance").Where(r => (allDates.IsChecked == true || r.S("date") == date.Value()) &&
            (group.Value() == "" || r.S("groupId") == group.Value())).ToArray();
        row.Children.Add(Ui.Button("Apply filter", () => list.SetRows(Filter().Select(r => Row(r, r.S("date"), r.S("groupName"), state.TeamName(r.S("teamId")),
            r.P("permit").S("code"), r.B("isSuperseded") ? "Superseded" : "Current", r.P("approvals").ValueKind == JsonValueKind.Object ? r.P("approvals").EnumerateObject().Count().ToString() : "0")))));
        Card(row, Ui.Row(Act("View details", () => ShowAttendance(list.RequireSelection())), Act("View permit", () => PreviewPermit(list.RequireSelection())), Act("Save permit", () => SavePermit(list.RequireSelection())),
            Act("Print selected", () =>
            {
                var r = list.RequireSelection(); Print("Attendance · " + r.S("date"), ["Worker", "Presence", "Hours", "Regular", "OT", "Rate"], AttendanceRows(r)); return Task.CompletedTask;
            }),
            Act("Print filtered daily records", () =>
            {
                if (allDates.IsChecked == true) throw new InvalidOperationException("Select a single date to print a daily report.");
                var rows = Filter().Where(r => !r.B("isSuperseded")).SelectMany(r => AttendanceRows(r).Select(line => new[] { r.S("groupName"), state.TeamName(r.S("teamId")), r.P("permit").S("code"), line[0], line[1], line[2], line[3], line[4] }));
                Print("Daily attendance " + date.Value(), ["Group", "Team", "PTW", "Worker", "Presence", "Hours", "Regular", "OT"], rows); return Task.CompletedTask;
            }),
            Act("Export loaded report summary", () =>
            {
                ExportCsv("attendance.csv", ["Date", "Group", "Team", "PTW", "Status"], Filter().Select(r => new[]
                    { r.S("date"), r.S("groupName"), state.TeamName(r.S("teamId")), r.P("permit").S("code"), r.B("isSuperseded") ? "Superseded" : "Current" })); return Task.CompletedTask;
            }),
            Act("Delete selected attendance", async () =>
            {
                var r = list.RequireSelection();
                if (r.S("teamId") == "") throw new InvalidOperationException("Legacy attendance cannot be individually deleted through the existing API.");
                if (Confirm("Permanently delete attendance, permit evidence and approvals? Payroll changes.")) await Change(() =>
                    api.DeleteAsync($"groups/{r.S("groupId")}/teams/{r.S("teamId")}/activity/attendance/{r.S("id")}"));
            }, danger: true)), list);
    }
    private string payrollMonth = DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture), payrollGroup = "";
    private async Task Payroll()
    {
        Section("Accounts & payroll", "Server-calculated estimated gross wages. This is not a payslip or proof of payment.");
        var month = Ui.Input(payrollMonth); month.Width = 125;
        var group = Ui.Combo([new Choice("", "All groups"), ..GroupChoices()], payrollGroup);
        var policy = state.Data.D("overtimeMultiplier");
        Card(Ui.Row(Ui.Stack(Ui.Text("Month (YYYY-MM)", 12, Ui.Muted), month), Ui.Stack(Ui.Text("Group", 12, Ui.Muted), group),
            Act("Load payroll", async () =>
            {
                if (!DateTime.TryParseExact(month.Text.Trim(), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                    throw new InvalidOperationException("Enter month as YYYY-MM.");
                payrollMonth = month.Text.Trim(); payrollGroup = group.Value(); await RenderPage();
            }, true), Act($"OT policy ({policy:0.0}×)", async () =>
            {
                var f = new FormDialog(this, "Overtime policy", "Applies to future attendance. Regular hours are capped at eight per report.");
                var selected = f.ChoiceField("Multiplier", Ui.Choices("1.0", "1.5", "2.0"), policy.ToString("0.0", CultureInfo.InvariantCulture));
                if (f.Confirm()) await Change(() => api.PostAsync("settings/overtime", new { multiplier = Ui.Number(selected.Value(), "multiplier", 1, 2) }));
            })));
        var data = await api.GetAsync("payroll?month=" + Uri.EscapeDataString(payrollMonth) + (payrollGroup == "" ? "" : "&groupId=" + payrollGroup));
        string[] headers = ["Worker", "Regular hours", "Overtime hours", "Regular pay", "Overtime pay", "Gross", "Missing rate"];
        string[] Map(JsonElement w) => [w.S("personName"), w.S("regularHours"), w.S("overtimeHours"),
            Json.Money(w.D("regularPay")), Json.Money(w.D("overtimePay")), Json.Money(w.D("gross")), w.B("missingRate") ? "Yes" : "No"];
        var workers = data.A("workers");
        var lines = data.A("lines");
        var view = Table(headers, workers.Select(w => Row(w, Map(w))));
        Card(Ui.Text("Estimated gross", 14, Ui.Muted), Ui.Text(Json.Money(data.D("totalGross")), 32, Ui.Accent, true),
            Ui.Row(Act("Print / save PDF", () => { Print("Monthly payroll " + payrollMonth, headers, workers.Select(Map)); return Task.CompletedTask; }),
                Act("Export wage summary CSV", () => { ExportCsv("payroll-" + payrollMonth + ".csv", headers, workers.Select(Map)); return Task.CompletedTask; })),
            view);
        string[] detailHeads = ["Date", "Worker", "Group", "Regular", "OT", "Rate", "Gross"];
        string[] Detail(JsonElement l) => [l.S("date"), l.S("personName"), state.GroupName(l.S("groupId")), l.S("regularHours"), l.S("overtimeHours"),
            l.P("rate").Exists() ? Json.Money(l.D("rate")) : "Missing", Json.Money(l.D("gross"))];
        Card(Ui.Text("Attendance ledger", 17, Ui.Ink, true), Ui.Row(Act("Export detailed ledger CSV", () =>
            { ExportCsv("payroll-details-" + payrollMonth + ".csv", detailHeads, lines.Select(Detail)); return Task.CompletedTask; })),
            Table(detailHeads, lines.Select(l => Row(l, Detail(l)))));
    }
    private void Print(string report, string[] headers, IEnumerable<string[]> rows)
    {
        var dialogue = new PrintDialog(); if (dialogue.ShowDialog() != true) return;
        var document = new FlowDocument { FontFamily = new FontFamily("Segoe UI"), FontSize = 11,
            PagePadding = new Thickness(35), PageWidth = dialogue.PrintableAreaWidth, PageHeight = dialogue.PrintableAreaHeight, ColumnWidth = Math.Max(100, dialogue.PrintableAreaWidth - 70) };
        document.Blocks.Add(new Paragraph(new Run("CYTECH ENGINEERING  /  MANPOWER")) { FontSize = 12, Foreground = Ui.Accent });
        document.Blocks.Add(new Paragraph(new Run(report)) { FontSize = 20, FontWeight = FontWeights.Bold });
        var table = new System.Windows.Documents.Table { CellSpacing = 0 };
        foreach (var _ in headers) table.Columns.Add(new TableColumn());
        var group = new TableRowGroup(); table.RowGroups.Add(group);
        void Add(string[] cells, bool heading)
        {
            var row = new TableRow(); group.Rows.Add(row);
            foreach (var cell in cells)
                row.Cells.Add(new TableCell(new Paragraph(new Run(cell)) { Margin = new Thickness(3), FontWeight = heading ? FontWeights.Bold : FontWeights.Normal })
                    { BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 0, 0, 1), Background = heading ? Ui.Paper : Ui.White });
        }
        Add(headers, true); foreach (var row in rows) Add(row, false);
        document.Blocks.Add(table);
        document.Blocks.Add(new Paragraph(new Run("Generated from Cytech Manpower · " + DateTime.Now.ToString("g") + " · Estimated wages are not payment confirmation.")));
        dialogue.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, report);
    }
    private void ExportCsv(string filename, string[] headers, IEnumerable<string[]> rows)
    {
        var save = new SaveFileDialog { FileName = filename, Filter = "CSV file (*.csv)|*.csv", DefaultExt = ".csv", OverwritePrompt = true };
        if (save.ShowDialog(this) != true) return;
        static string Escape(string s)
        {
            // Guard spreadsheet-formula injection from names, notes and other server data.
            if (s.TrimStart().StartsWith('=') || s.TrimStart().StartsWith('+') || s.TrimStart().StartsWith('-') || s.TrimStart().StartsWith('@') ||
                s.StartsWith('\t') || s.StartsWith('\r') || s.StartsWith('\n')) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
        var lines = new[] { headers }.Concat(rows).Select(r => string.Join(",", r.Select(Escape)));
        System.IO.File.WriteAllLines(save.FileName, lines, new System.Text.UTF8Encoding(true));
    }
}
