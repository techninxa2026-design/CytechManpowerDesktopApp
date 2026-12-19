using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Cytech.Manpower.Core;

namespace Cytech.Manpower.Desktop;

public sealed partial class MainWindow
{
    private void Notices()
    {
        Section("Public work notices", "Company, site and work-day assignments targeted to selected workers.");
        var list = Table(["Company", "Location", "Date", "Reporting time", "Team", "Workers"], state.Data.A("workNotices")
            .Select(n => Row(n, n.S("company"), n.S("location"), n.S("date"), n.S("reportingTime"),
                state.TeamName(n.S("teamId")), string.Join(", ", n.Ids("memberIds").Select(state.Name)))));
        var bar = Ui.Row(Act("Read selected", () =>
        {
            var n = list.RequireSelection();
            MessageBox.Show(this, $"{n.S("company")}\n{n.S("location")} · {n.S("date")} · {n.S("reportingTime")}\n\n{n.S("instructions")}\n\n{string.Join(", ", n.Ids("memberIds").Select(state.Name))}", "Public work notice");
            return Task.CompletedTask;
        }));
        if (state.CanSchedule)
        {
            bar.Children.Insert(0, Act("Publish work notice", () => NoticeEditor(false), true));
            bar.Children.Add(Act("Request permanent-worker approval", () => NoticeEditor(true)));
        }
        Card(bar, list);
    }
    private async Task NoticeEditor(bool request)
    {
        var select = new FormDialog(this, request ? "Request outside work consent" : "Choose team", "Select the team responsible for the assignment.", "Continue");
        var team = select.ChoiceField("Team", TeamChoices(), blank: true);
        if (!select.Confirm(() => team.Value() == "" ? "Select a team." : null)) return;
        var id = team.Value(); var selectedTeam = state.Team(id);
        var f = new FormDialog(this, request ? "Request Engineer approval" : "Publish public work notice",
            request ? "Approval is specific to the selected workers, team, requester, company, site and date. Publish the notice only after approval." :
            "The server enforces same-day conflicts, approved leave, permanent worker ownership and role permissions.", request ? "Request approval" : "Publish");
        var company = f.TextField("Company"); var location = f.TextField("Work location");
        var date = f.Field("Work date", Ui.Date());
        var time = f.TextField("Reporting time", "08:00 AM");
        var instructions = f.TextField("Instructions", multiline: true);
        var workers = f.Pick("Workers in selected team", WorkerChoices(selectedTeam.Ids("memberIds")));
        if (!f.Confirm(() => workers.Values.Length == 0 ? "Select at least one worker." : null)) return;
        var companyName = Ui.Req(company.Text, "company"); var site = Ui.Req(location.Text, "location");
        if (request)
        {
            var result = await api.PostAsync("permanent-work/requests", new { teamId = id, workDate = date.Value(),
                company = companyName, location = site, memberIds = workers.Values });
            MessageBox.Show(this, result.S("message", "Approval requested."), Title);
        }
        else await Change(() => api.PostAsync("notices", new { company = companyName, location = site, date = date.Value(), reportingTime = Ui.Req(time.Text, "reporting time"),
            instructions = instructions.Text, memberIds = workers.Values, teamId = id }));
    }
    private async Task Appeals()
    {
        Section("Member appeals", "Members request leave; assigned engineers review first, then a global administrator gives final approval.");
        var result = await api.GetAsync("appeals");
        var list = Table(["Worker", "Group", "Date", "Reason", "Explanation", "Status", "Engineer", "Admin"], result.A("appeals")
            .Select(a => Row(a, a.S("memberName"), a.S("groupName"), a.S("date"), a.S("category"), a.S("explanation"),
                a.S("status"), a.S("engineerName"), a.S("adminName"))));
        var bar = new WrapPanel();
        if (result.B("canSubmit")) bar.Children.Add(Act("Submit appeal", SubmitAppeal, true));
        bar.Children.Add(Act("Read appeal", () =>
        {
            var a = list.RequireSelection();
            MessageBox.Show(this, $"{a.S("memberName")} · {a.S("groupName")}\n{a.S("date")} · {a.S("category")}\n{a.S("explanation")}\nStatus: {a.S("status")}", "Appeal");
            return Task.CompletedTask;
        }));
        bar.Children.Add(Act("Cancel my pending appeal", async () =>
        {
            var a = list.RequireSelection();
            if (!a.B("canCancel")) throw new InvalidOperationException("You cannot cancel this appeal.");
            if (Confirm("Cancel this appeal?")) await Change(() => api.PostAsync($"appeals/{a.S("id")}/cancel"));
        }));
        if (state.Admin || state.HasEngineer)
        {
            bar.Children.Add(Act("Approve", () => DecideAppeal(list.RequireSelection(), true), true));
            bar.Children.Add(Act("Reject", () => DecideAppeal(list.RequireSelection(), false), danger: true));
        }
        Card(bar, list);
    }
    private async Task SubmitAppeal()
    {
        var f = new FormDialog(this, "Submit member appeal", "Choose a group where you are assigned as Member and a date within the server's allowed range.", "Submit");
        var group = f.ChoiceField("Group", state.Groups.Where(g => g.A("members").Any(m => m.S("personId") == state.UserId && m.S("role") == "member"))
            .Select(g => new Choice(g.S("id"), g.S("name"))), blank: true);
        var date = f.Field("Work date", Ui.Date());
        var reasons = new[] {
            new Choice("illness", "Illness"), new Choice("family_emergency", "Family emergency"),
            new Choice("urgent_personal", "Urgent personal matter"), new Choice("medical_appointment", "Medical appointment"),
            new Choice("transport_issue", "Transport disruption"), new Choice("other", "Other") };
        var reason = f.ChoiceField("Reason", reasons);
        var explanation = f.TextField("Explanation", multiline: true);
        if (f.Confirm(() => group.Value() == "" ? "Select an assigned group." : null))
            await Change(() => api.PostAsync("appeals", new { groupId = group.Value(), workDate = date.Value(), category = reason.Value(), explanation = explanation.Text }));
    }
    private async Task DecideAppeal(JsonElement a, bool approve)
    {
        var stage = a.B("canEngineerReview") ? "engineer" : a.B("canAdminReview") ? "admin" : "";
        if (stage == "") throw new InvalidOperationException("This appeal is not awaiting your decision.");
        if (Confirm($"{(approve ? "Approve" : "Reject")} this appeal at the {stage} stage?"))
            await Change(() => api.PostAsync($"appeals/{a.S("id")}/{stage}", new { approve }));
    }
    private string availabilityDate = Json.Day(DateTime.Today);
    private async Task Availability()
    {
        Section("Worker availability", "Check available workers, occupied assignments and approved leave. Other teams' private assignments are redacted by the server.");
        var date = Ui.Date(availabilityDate);
        Card(Ui.Row(date, Act("Check date", async () => { availabilityDate = date.Value(); await RenderPage(); }, true)));
        var result = await api.GetAsync($"availability?date={Uri.EscapeDataString(availabilityDate)}");
        var workers = result.A("workers");
        Card(Ui.Text($"{workers.Count(w => w.B("available"))} available / {workers.Length} workers", 20, Ui.Accent, true),
            Table(["Worker", "Status", "Team (if visible)", "Company (if visible)"],
                workers.Select(w => Row(w, w.S("name"), w.S("status").Replace('_', ' '), w.S("teamName", "—"), w.S("company", "—")))));
    }
    private async Task PermanentWorkers()
    {
        Section("Permanent workers", "Permanent ownership is managed through Teams. Outside assignments require one-time approval from the responsible engineer.");
        var result = await api.GetAsync("permanent-work");
        var roster = Table(["Worker", "Team", "Legacy company", "Legacy location", "Created"], result.A("permanent")
            .Select(p => Row(p, p.S("workerName"), p.S("teamName"), p.S("company"), p.S("location"), Json.Timestamp(p.S("createdAt")))), 260);
        Card(Ui.Text("Visible permanent roster", 17, Ui.Ink, true),
            Ui.Row(Act("Request outside-work consent", () => NoticeEditor(true), true)), roster);
        var requests = Table(["Worker", "Requester", "Company", "Location", "Date", "Status"], result.A("requests")
            .Select(r => Row(r, r.S("workerName"), r.S("requesterName"), r.S("company"), r.S("location"), r.S("date"), r.S("status"))));
        var actions = new WrapPanel();
        if (!state.Admin && state.HasEngineer)
        {
            actions.Children.Add(Act("Approve request", () => ReviewPermanent(requests.RequireSelection(), true), true));
            actions.Children.Add(Act("Decline request", () => ReviewPermanent(requests.RequireSelection(), false), danger: true));
            if (result.B("canManage")) actions.Children.Add(Act("Release legacy ownership", async () =>
            {
                var p = roster.RequireSelection();
                if (p.S("teamId") != "") throw new InvalidOperationException("Team permanence must be changed in Teams by Admin.");
                if (Confirm("Release this legacy permanent worker?")) await Change(() => api.PostAsync("permanent-work/toggle",
                    new { workerId = p.S("workerId"), teamId = (string?)null, company = p.S("company"), location = p.S("location"), active = false }));
            }));
        }
        Card(Ui.Text("Outside-work requests", 17, Ui.Ink, true), actions, requests);
    }
    private async Task ReviewPermanent(JsonElement request, bool approve)
    {
        if (!request.B("canReview")) throw new InvalidOperationException("Only the responsible engineer can review this request.");
        if (Confirm(approve ? "Approve this specific worker/site/date once?" : "Decline this outside-work request?"))
            await Change(() => api.PostAsync($"permanent-work/requests/{request.S("id")}/review", new { approve }));
    }
    private async Task Notifications()
    {
        Section("Notifications", "Server-backed inbox shared with web and Android. Read status is synchronized.");
        var result = await api.GetAsync("notifications?take=200");
        alerts.Text = $"Notifications: {result.D("unreadCount"):0} unread";
        var list = Table(["Title", "Message", "Priority", "Received", "Read"], result.A("notifications").Select(n =>
            Row(n, n.S("title"), n.S("message"), n.S("priority"), Json.Timestamp(n.S("createdAt")), n.B("isRead") ? "Read" : "Unread")));
        Card(Ui.Row(Act("Open notification", async () =>
        {
            var n = list.RequireSelection();
            if (!n.B("isRead")) await api.PostAsync($"notifications/{n.S("id")}/read");
            MessageBox.Show(this, n.S("message"), n.S("title"));
            var g = n.S("groupId"); var t = n.S("teamId");
            await RefreshData();
            if (state.Group(g).Exists() && state.Role(state.Group(g), t) != "" && Confirm("Open the related group workspace?"))
            {
                groupId = g; teamId = t; roomTab = n.S("workEventId") != "" ? "Work events" :
                    n.S("title").Contains("attendance", StringComparison.OrdinalIgnoreCase) ? "Attendance" :
                    n.S("title").Contains("issue", StringComparison.OrdinalIgnoreCase) ? "Issues" : "Notices";
                await Go("Groups & teams");
            }
            else await RenderPage();
        }, true), Act("Mark selected read", () => Change(() => api.PostAsync($"notifications/{list.RequireSelection().S("id")}/read"))),
            Act("Mark all read", () => Change(() => api.PostAsync("notifications/read-all")))), list);
        if (state.Admin)
        {
            var sent = await api.GetAsync("notifications/sent?take=200");
            Card(Ui.Text("Announcements sent", 17, Ui.Ink, true), Ui.Row(Act("Send announcement", SendNotification, true)),
                Table(["Title", "Audience", "Recipients", "Read", "Unread", "Created"], sent.A("notifications").Select(n => Row(n,
                    n.S("title"), n.S("audienceType"), n.S("recipientCount"), n.S("readCount"), n.S("unreadCount"), Json.Timestamp(n.S("createdAt")))), 270));
        }
    }
    private async Task SendNotification()
    {
        var f = new FormDialog(this, "Send announcement", "Choose a recipient audience. The server snapshots recipients and creates durable inbox receipts.", "Send");
        var title = f.TextField("Title"); var text = f.TextField("Message", multiline: true);
        var category = f.ChoiceField("Category", Ui.Choices("general", "operations", "maintenance", "safety"));
        var priority = f.ChoiceField("Priority", Ui.Choices("normal", "important", "urgent"));
        var audience = f.ChoiceField("Audience", Ui.Choices("all", "group", "people"));
        var group = f.ChoiceField("Group (for group audience)", GroupChoices(), blank: true);
        var people = f.Pick("Workers (for selected people)", WorkerChoices());
        if (!f.Confirm(() => audience.Value() == "group" && group.Value() == "" ? "Choose a group." :
            audience.Value() == "people" && people.Values.Length == 0 ? "Choose recipients." : null)) return;
        if (Confirm("Send this announcement to the selected audience?"))
            await Change(() => api.PostAsync("notifications", new { title = Ui.Req(title.Text, "title"), message = Ui.Req(text.Text, "message"),
                category = category.Value(), priority = priority.Value(), audience = audience.Value(),
                groupId = audience.Value() == "group" ? Ui.Optional(group.Value()) : null,
                recipientIds = audience.Value() == "people" ? people.Values : Array.Empty<string>() }));
    }
}
