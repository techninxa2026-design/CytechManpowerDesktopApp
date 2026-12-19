using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cytech.Manpower.Core;
using Microsoft.Win32;

namespace Cytech.Manpower.Desktop;

public sealed partial class MainWindow
{
    private string RoomPath => $"groups/{groupId}/teams/{teamId}";
    private string? RoomTeam => Ui.Optional(teamId);
    private string RoomRole => state.Role(state.Group(groupId), teamId);
    private bool RoomPublisher => RoomRole is "admin" or "supervisor";
    private bool InRoom(JsonElement r) => state.CanSee(r, groupId, teamId);

    private async Task GroupsPage()
    {
        Section("Group workspaces", "Choose a group and its team. Chat, notices, issues and attendance are isolated by team.");
        if (state.Admin) body.Children.Add(Ui.Row(Act("Create group", () => GroupEditor(default), true)));
        if (state.Groups.Length == 0) { Card(Ui.Text("No accessible groups yet. An administrator can assign access.")); return; }
        if (!state.Group(groupId).Exists()) { groupId = state.Groups[0].S("id"); teamId = ""; }
        var groupSelect = Ui.Combo(GroupChoices(), groupId); groupSelect.MinWidth = 280;
        var group = state.Group(groupId);
        var links = group.A("teamAssignments");
        if (links.Length > 0 && !links.Any(l => l.S("teamId") == teamId)) teamId = links[0].S("teamId");
        if (links.Length == 0) teamId = "";
        var teamSelect = Ui.Combo(links.Select(l => new Choice(l.S("teamId"), state.TeamName(l.S("teamId")) + " · " + l.S("role"))), teamId);
        teamSelect.MinWidth = 250;
        var selectors = Ui.Row(Ui.Stack(Ui.Text("Group", 12, Ui.Muted), groupSelect),
            Ui.Stack(Ui.Text("Team workspace", 12, Ui.Muted), teamSelect),
            Act("Open", async () =>
            {
                var next = groupSelect.Value();
                teamId = next == groupId ? teamSelect.Value() : "";
                groupId = next; roomTab = "Chat"; await RenderPage();
            }, true));
        var actions = new WrapPanel();
        if (group.P("imageUrl").Exists()) actions.Children.Add(Act("View group cover", () => PreviewImage($"groups/{groupId}/image", group.S("name"))));
        if (state.Admin)
        {
            actions.Children.Add(Act("Edit group", () => GroupEditor(group)));
            actions.Children.Add(Act("Manage linked teams", () => LinkTeams(group)));
            if (links.Length == 0) actions.Children.Add(Act("Legacy member roles", () => LegacyRoles(group)));
            actions.Children.Add(Act("Delete group permanently", () => DeleteGroup(group), danger: true));
        }
        Card(selectors, Ui.Text($"{group.S("name")}  /  {state.TeamName(teamId)}", 20, Ui.Ink, true),
            Ui.Text(group.S("description"), 13, Ui.Muted), Ui.Text("Workspace role: " + RoomRole, 13, Ui.Muted), actions);
        if (RoomRole == "") { Card(Ui.Text("No assigned team access.")); return; }
        var tabs = new WrapPanel { Margin = new Thickness(0, 2, 0, 12) };
        foreach (var tab in new[] { "Chat", "Notices", "Work events", "Attendance", "Issues", "People" })
            tabs.Children.Add(Act(tab, async () => { roomTab = tab; await RenderPage(); }, roomTab == tab));
        body.Children.Add(tabs);
        switch (roomTab)
        {
            case "Chat": ChatRoom(); break;
            case "Notices": TeamNotices(); break;
            case "Work events": await WorkEvents(); break;
            case "Attendance": RoomAttendance(); break;
            case "Issues": Issues(); break;
            case "People": RoomPeople(); break;
        }
    }
    private async Task GroupEditor(JsonElement group)
    {
        var f = new FormDialog(this, group.Exists() ? "Edit group" : "Create group", "Group identity and optional cover image.");
        var name = f.TextField("Group name", group.S("name"));
        var desc = f.TextField("Description", group.S("description"), true);
        var image = f.FileField("Cover image (optional)", Ui.ImageFilter);
        if (!f.Confirm()) return;
        var result = await api.PostAsync("groups", new { id = Ui.Optional(group.S("id")), name = Ui.Req(name.Text, "group name"), description = desc.Text.Trim() });
        var id = result.S("id", group.S("id"));
        groupId = id; teamId = "";
        if (image.Text != "")
            await api.MultipartAsync(HttpMethod.Post, $"groups/{id}/image", new Dictionary<string, string>(), [new Upload("image", image.Text)]);
        await Reload();
    }
    private async Task LinkTeams(JsonElement group)
    {
        var f = new FormDialog(this, "Link teams to group", "Select whole teams. Saving synchronizes membership and permissions; existing team workspaces are isolated.", "Save team links", 680);
        var inputs = new List<(string id, CheckBox include, ComboBox role, DatePicker date)>();
        foreach (var team in state.Teams)
        {
            var id = team.S("id"); var prior = group.A("teamAssignments").FirstOrDefault(t => t.S("teamId") == id);
            var box = new CheckBox { Content = "Link this team", IsChecked = prior.Exists() };
            var role = Ui.Combo(Ui.Choices("auto", "member", "supervisor", "engineer"), prior.S("role", "auto"));
            var date = Ui.Date(prior.S("assignedOn"));
            f.Field(team.S("name"), Ui.Row(box, role, date));
            inputs.Add((id, box, role, date));
        }
        if (!f.Confirm()) return;
        if (!Confirm("Replace the group’s linked teams with the selected roster? This changes active access permissions.")) return;
        await Change(() => api.PutAsync($"groups/{group.S("id")}/teams",
            new { teams = inputs.Where(x => x.include.IsChecked == true).Select(x => new { teamId = x.id, role = x.role.Value(), assignedOn = x.date.Value() }) }));
    }
    private async Task LegacyRoles(JsonElement group)
    {
        var f = new FormDialog(this, "Legacy group roles", "For groups with no linked teams. Select individual assignments, or use Manage linked teams for the preferred structure.", "Replace assignments", 680);
        var inputs = new List<(string id, ComboBox role, DatePicker date)>();
        foreach (var person in WorkerChoices())
        {
            var prior = group.A("members").FirstOrDefault(m => m.S("personId") == person.Id);
            var role = Ui.Combo([new Choice("", "Unassigned"), ..Ui.Choices(roles)], prior.S("role"));
            var date = Ui.Date(prior.S("assignedOn"));
            f.Field(person.Label, Ui.Row(role, date)); inputs.Add((person.Id, role, date));
        }
        if (!f.Confirm()) return;
        if (!Confirm("Replace this legacy group’s member assignments?")) return;
        await Change(() => api.PutAsync($"groups/{group.S("id")}/assignments",
            new { members = inputs.Where(x => x.role.Value() != "").Select(x => new { personId = x.id, role = x.role.Value(), assignedOn = x.date.Value() }) }));
    }
    private async Task DeleteGroup(JsonElement group)
    {
        var f = new FormDialog(this, "Permanently delete group", "This permanently removes chat, issues, notices, work events, attendance, approvals, and affects payroll. There is no restore.", "Permanently delete");
        var text = f.TextField($"Type the exact group name: {group.S("name")}");
        if (!f.Confirm(() => text.Text == group.S("name") ? null : "The group name must match exactly.")) return;
        await Change(() => api.DeleteAsync($"groups/{group.S("id")}", new { confirmation = text.Text }));
    }
    private async Task DeleteRoomRecord(string kind, JsonElement row)
    {
        if (teamId == "") throw new InvalidOperationException("Individual deletion requires a linked team workspace.");
        if (!Confirm($"Permanently delete this {kind} record? This cannot be undone." +
            (kind == "attendance" ? " Payroll totals and permit evidence will change." : ""))) return;
        await Change(() => api.DeleteAsync($"{RoomPath}/activity/{kind}/{row.S("id")}"));
    }
    private void ChatRoom()
    {
        Section("Team conversation", "Messages update automatically while this workspace is open.");
        var events = state.Data.A("events").Where(InRoom).OrderBy(e => e.S("timestamp")).ToList();
        RowData Map(JsonElement e) => Row(e, Json.Timestamp(e.S("timestamp")), state.Name(e.S("authorId")), e.S("kind"), e.S("text"));
        var list = Table(["Time (BDT)", "Author", "Type", "Message"], events.Select(Map), 380);
        var message = Ui.Input(multiline: true);
        var panel = new WrapPanel();
        panel.Children.Add(Act("Send message", async () =>
        {
            await Change(() => api.PostAsync($"groups/{groupId}/messages", new { text = Ui.Req(message.Text, "message"), teamId = RoomTeam }));
        }, true));
        if (state.Admin && teamId != "") panel.Children.Add(Act("Delete selected chat", async () =>
        {
            var row = list.RequireSelection();
            if (row.S("kind") != "chat") throw new InvalidOperationException("Select a chat message, not a business event.");
            await DeleteRoomRecord("chat", row);
        }, danger: true));
        Card(list, message, panel);
        var capturedGroup = groupId; var capturedTeam = teamId;
        pollPage = async () =>
        {
            var newest = events.LastOrDefault().S("timestamp");
            var query = "?" + (capturedTeam == "" ? "" : "teamId=" + capturedTeam + "&")
                + (newest == "" ? "" : "since=" + Uri.EscapeDataString(newest));
            var result = await api.GetAsync($"groups/{capturedGroup}/events{query}");
            var ids = events.Select(e => e.S("id")).ToHashSet();
            var added = result.A().Where(e => ids.Add(e.S("id"))).ToArray();
            if (added.Length > 0) { events.AddRange(added); list.SetRows(events.OrderBy(e => e.S("timestamp")).Select(Map)); }
        };
    }
    private void TeamNotices()
    {
        Section("Team notices", "Operational announcements visible within the selected team.");
        if (teamId == "") { Card(Ui.Text("Team notices require a linked team.")); return; }
        var list = Table(["Title", "Message", "Author", "Published"], state.Data.A("teamNotices").Where(InRoom)
            .Select(n => Row(n, n.S("title"), n.S("text"), n.S("authorName"), Json.Timestamp(n.S("createdAt")))));
        var actions = new WrapPanel();
        if (RoomPublisher) actions.Children.Add(Act("Publish notice", async () =>
        {
            var f = new FormDialog(this, "Publish team notice"); var name = f.TextField("Title"); var text = f.TextField("Message", multiline: true);
            if (f.Confirm()) await Change(() => api.PostAsync($"{RoomPath}/notices", new { title = Ui.Req(name.Text, "title"), text = Ui.Req(text.Text, "message") }));
        }, true));
        if (state.Admin) actions.Children.Add(Act("Delete notice", () => DeleteRoomRecord("notice", list.RequireSelection()), danger: true));
        actions.Children.Add(Act("Read selected", () => { var n = list.RequireSelection(); MessageBox.Show(this, n.S("text"), n.S("title")); return Task.CompletedTask; }));
        Card(actions, list);
    }
    private async Task WorkEvents()
    {
        Section("Work events", "Schedule workers, attach protected documents and complete events on their planned ending date.");
        if (teamId == "") { Card(Ui.Text("Work events require a linked team.")); return; }
        var result = await api.GetAsync($"{RoomPath}/work-events");
        var list = Table(["Title", "Start", "Planned end", "Status", "Workers", "Document"],
            result.A("workEvents").Select(e => Row(e, e.S("title"), e.S("startDate"), e.S("endDate", "Not set"),
                e.P("endedAt").Exists() ? "Completed" : "Scheduled / active",
                string.Join(", ", e.Ids("memberIds").Select(state.Name)), e.S("documentName", "None"))));
        var actions = new WrapPanel();
        if (RoomPublisher)
        {
            actions.Children.Add(Act("Create work event", CreateWorkEvent, true));
            actions.Children.Add(Act("End selected event", async () =>
            {
                var e = list.RequireSelection(); if (e.P("endedAt").Exists()) throw new InvalidOperationException("This work event has ended.");
                if (Confirm("Complete this work event and notify the team?"))
                    await Change(() => api.PostAsync($"{RoomPath}/work-events/{e.S("id")}/end"));
            }));
        }
        actions.Children.Add(Act("View details", () =>
        {
            var e = list.RequireSelection();
            MessageBox.Show(this, $"{e.S("description")}\n\nWorkers: {string.Join(", ", e.Ids("memberIds").Select(state.Name))}", e.S("title"));
            return Task.CompletedTask;
        }));
        actions.Children.Add(Act("Save document", async () =>
        {
            var e = list.RequireSelection(); if (!e.B("hasDocument")) throw new InvalidOperationException("No attachment on this event.");
            await SaveDownload($"{RoomPath}/work-events/{e.S("id")}/document", e.S("documentName"));
        }));
        if (state.Admin) actions.Children.Add(Act("Delete event", () => DeleteRoomRecord("workevent", list.RequireSelection()), danger: true));
        Card(actions, list);
    }
    private async Task CreateWorkEvent()
    {
        var f = new FormDialog(this, "Create work event", "The server sends schedule and due-date notifications.");
        var name = f.TextField("Title"); var desc = f.TextField("Description", multiline: true);
        var start = f.Field("Starting date", Ui.Date());
        var hasEnd = f.Field("Planned ending date is known", new CheckBox());
        var end = f.Field("Ending date", Ui.Date()); end.IsEnabled = false;
        hasEnd.Checked += (_, _) => end.IsEnabled = true; hasEnd.Unchecked += (_, _) => end.IsEnabled = false;
        var roster = f.Pick("Assigned workers", WorkerChoices(state.Members(state.Group(groupId), teamId)));
        var document = f.FileField("Private document (optional, max 5 MB)", Ui.DocumentFilter);
        if (!f.Confirm(() => roster.Values.Length == 0 ? "Select at least one assigned worker." :
            hasEnd.IsChecked == true && end.SelectedDate < start.SelectedDate ? "End date must not precede start." : null)) return;
        var fields = new Dictionary<string, string>
        { ["title"] = Ui.Req(name.Text, "title"), ["description"] = desc.Text, ["startDate"] = start.Value(), ["memberIdsJson"] = JsonSerializer.Serialize(roster.Values) };
        if (hasEnd.IsChecked == true) fields["endDate"] = end.Value();
        await Change(() => api.MultipartAsync(HttpMethod.Post, $"{RoomPath}/work-events", fields, [new Upload("document", document.Text)]));
    }
    private void Issues()
    {
        Section("Engineer issues", "Assigned engineers report issues. Supervisors and administrators update their status.");
        var list = Table(["Issue", "Author", "Status", "Created"], state.Data.A("complaints").Where(InRoom)
            .Select(c => Row(c, c.S("text"), state.Name(c.S("authorId")), c.S("status"), Json.Timestamp(c.S("createdAt")))));
        var actions = new WrapPanel();
        if (RoomRole == "engineer") actions.Children.Add(Act("Raise issue", async () =>
        {
            var f = new FormDialog(this, "Raise an engineering issue"); var text = f.TextField("Issue details", multiline: true);
            if (f.Confirm()) await Change(() => api.PostAsync($"groups/{groupId}/complaints", new { text = Ui.Req(text.Text, "issue"), teamId = RoomTeam }));
        }, true));
        if (RoomPublisher) actions.Children.Add(Act("Update status", async () =>
        {
            var c = list.RequireSelection(); var f = new FormDialog(this, "Update issue status"); var status = f.ChoiceField("Status", Ui.Choices("Open", "Under Review", "Resolved"), c.S("status"));
            if (f.Confirm()) await Change(() => api.PostAsync($"groups/{groupId}/complaints/{c.S("id")}/status", new { status = status.Value(), teamId = RoomTeam }));
        }));
        if (state.Admin && teamId != "") actions.Children.Add(Act("Delete issue", () => DeleteRoomRecord("issue", list.RequireSelection()), danger: true));
        actions.Children.Add(Act("Read selected", () => { var c = list.RequireSelection(); MessageBox.Show(this, c.S("text"), "Issue"); return Task.CompletedTask; }));
        Card(actions, list);
    }
    private void RoomPeople()
    {
        var group = state.Group(groupId);
        Section("Assigned people");
        Card(Table(["Worker", "Username", "Role"], state.Members(group, teamId).Select(id =>
        {
            var p = state.Person(id);
            var role = teamId == "" ? group.A("members").FirstOrDefault(m => m.S("personId") == id).S("role") :
                group.A("teamAssignments").FirstOrDefault(t => t.S("teamId") == teamId).S("role");
            return Row(p, p.S("name"), p.S("username"), role == "auto" ? p.S("requestedRole") : role);
        })));
    }
    private void RoomAttendance()
    {
        Section("Attendance", "Server-verified Work Permit evidence and engineer approvals.");
        var list = AttendanceTable(state.Data.A("attendance").Where(InRoom));
        var actions = Ui.Row(Act("View attendance", () => ShowAttendance(list.RequireSelection())),
            Act("View permit", () => PreviewPermit(list.RequireSelection())), Act("Save permit", () => SavePermit(list.RequireSelection())));
        if (RoomPublisher) actions.Children.Insert(0, Act("Publish attendance", PublishAttendance, true));
        if (RoomRole == "engineer") actions.Children.Add(Act("Approve selected", () => ApproveReport(list.RequireSelection())));
        if (state.Admin && teamId != "") actions.Children.Add(Act("Delete attendance", () => DeleteRoomRecord("attendance", list.RequireSelection()), danger: true));
        Card(actions, list);
    }
    private async Task PublishAttendance()
    {
        var f = new FormDialog(this, "Scan Work Permit", "Step 1 of 2: upload a clear whole-page Work Permit image. OCR is performed on the server.", "Scan permit");
        var file = f.FileField("Permit photo (max 20 MB)", Ui.ImageFilter);
        var date = f.Field("Work date", Ui.Date());
        if (!f.Confirm(() => file.Text == "" ? "Select a permit photo." : null)) return;
        var fields = new Dictionary<string, string> { ["groupId"] = groupId };
        if (teamId != "") fields["teamId"] = teamId;
        var scan = await api.MultipartAsync(HttpMethod.Post, "attendance/scan", fields, [new Upload("permit", file.Text)]);
        var code = scan.S("code");
        var confirm = new FormDialog(this, "Confirm attendance", "Step 2 of 2: visually check the printed five-digit PTW code, then enter every assigned worker’s hours.", "Publish official attendance", 720);
        try { confirm.Field("Original permit preview", LoadImage(System.IO.File.ReadAllBytes(file.Text), 230)); }
        catch { confirm.Info("This image format could not be previewed. Check the original file in your image viewer before confirming."); }
        var codeBox = confirm.TextField("Detected PTW code — compare with original image", code);
        confirm.Info(scan.S("instructions"));
        var roster = new List<(string id, CheckBox present, TextBox hours)>();
        foreach (var id in state.Members(state.Group(groupId), teamId))
        {
            var present = new CheckBox { Content = "Present", IsChecked = true, MinWidth = 95, VerticalAlignment = VerticalAlignment.Center };
            var hours = Ui.Input("8"); hours.Width = 110;
            present.Unchecked += (_, _) => { hours.Text = "0"; hours.IsEnabled = false; };
            present.Checked += (_, _) => { hours.IsEnabled = true; hours.Text = "8"; };
            confirm.Field(state.Name(id) + " — hours (0–24, half-hour increments)", Ui.Row(present, hours));
            roster.Add((id, present, hours));
        }
        if (!confirm.Confirm(() =>
        {
            if (codeBox.Text.Trim() != code || code.Length != 5 || !code.All(char.IsDigit)) return "The confirmation must exactly match the five-digit OCR code.";
            if (roster.Count == 0) return "No active assigned workers.";
            foreach (var r in roster)
            {
                var h = Ui.Number(r.hours.Text, "hours", 0, 24); if (h * 2 != decimal.Truncate(h * 2)) return "Use half-hour increments.";
            }
            return null;
        })) return;
        fields["workDate"] = date.Value(); fields["confirmedCode"] = codeBox.Text.Trim();
        fields["linesJson"] = JsonSerializer.Serialize(roster.Select(r => new { personId = r.id, present = r.present.IsChecked == true,
            hours = r.present.IsChecked == true ? Ui.Number(r.hours.Text, "hours", 0, 24) : 0 }));
        if (!Confirm("Publish this official attendance? A previous report for the same team/date will be superseded and requires new approvals.")) return;
        await Change(() => api.MultipartAsync(HttpMethod.Post, "attendance/publish", fields, [new Upload("permit", file.Text)]));
    }
    private static Image LoadImage(byte[] bytes, double height)
    {
        using var stream = new System.IO.MemoryStream(bytes);
        var bitmap = new BitmapImage();
        bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.DecodePixelWidth = 1200; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
        return new Image { Source = bitmap, MaxHeight = height, Stretch = Stretch.Uniform };
    }
    private Task PreviewPermit(JsonElement r) => PreviewImage($"attendance/{r.S("id")}/permit", "PTW " + r.P("permit").S("code"));
    private async Task PreviewImage(string route, string title)
    {
        var file = await api.DownloadAsync(route);
        if (!file.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The server did not return an image.");
        try
        {
            var f = new FormDialog(this, title, "Authenticated private image", "Close", 850);
            f.Field("Preview", LoadImage(file.Bytes, 520)); f.Confirm();
        }
        catch (NotSupportedException) { throw new InvalidOperationException("Windows cannot preview this image format. Use Save to view it in an external image viewer."); }
    }
    private async Task SavePermit(JsonElement r) => await SaveDownload($"attendance/{r.S("id")}/permit", $"PTW-{r.P("permit").S("code")}.jpg");
    private async Task SaveDownload(string route, string fallback)
    {
        var result = await api.DownloadAsync(route);
        var filename = result.Filename == "attachment" ? fallback : result.Filename;
        if (result.Filename == "attachment" && result.MediaType.StartsWith("image/"))
            filename = System.IO.Path.ChangeExtension(filename, result.MediaType switch { "image/png" => ".png", "image/webp" => ".webp", _ => ".jpg" });
        var save = new SaveFileDialog { FileName = System.IO.Path.GetFileName(filename), OverwritePrompt = true, Filter = "All files|*.*" };
        if (save.ShowDialog(this) == true) await System.IO.File.WriteAllBytesAsync(save.FileName, result.Bytes);
    }
}
