using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;

namespace Cytech.Manpower.Desktop;

// In-process, isolated UI rendering exercise. Never connects to production.
public sealed partial class MainWindow
{
    internal async Task SmokeAllPages()
    {
        timer.Stop();
        foreach (var role in new[] { "admin", "engineer", "supervisor", "member" })
        {
            await api.LoginAsync(role, "fixture-only-password");
            await RefreshData(); BuildShell(); timer.Stop();
            var pages = new List<string> { "Overview", "Groups & teams", "Public notices", "Appeals", "Notifications", "Profile" };
            if (state.CanSchedule) pages.AddRange(["Worker availability", "Permanent workers"]);
            if (state.HasEngineer) pages.Add("Engineering approvals");
            if (state.Admin) pages.AddRange(["Users & roles", "Teams", "Worker rates", "Attendance records", "Payroll", "Stock overview", "Item register", "Suppliers"]);
            foreach (var destination in pages)
            {
                await Go(destination);
                UpdateLayout();
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (destination == "Groups & teams")
                    foreach (var tab in new[] { "Chat", "Notices", "Work events", "Attendance", "Issues", "People" })
                    {
                        roomTab = tab; await RenderPage(); UpdateLayout();
                        await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    }
            }
            await api.LogoutAsync(); LoginScreen(); UpdateLayout();
        }
    }
}
internal sealed class DesktopSmokeHandler : HttpMessageHandler
{
    private string role = "member";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/auth/login"))
        {
            using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            role = payload.RootElement.GetProperty("username").GetString()!;
            return Reply(new { token = "fixture", user = User() });
        }
        if (path.EndsWith("/auth/logout")) return new HttpResponseMessage(HttpStatusCode.NoContent);
        if (path.EndsWith("/bootstrap"))
        {
            var person = User();
            return Reply(new
            {
                schemaVersion = 1, currentUserId = "worker1", user = person,
                people = new[] { person, new SmokePerson("worker2", "Worker Two", "two", "member", false, true, false, 200m) },
                teams = new[] { new { id = "team1", name = "Electrical", description = "Fixture team", memberIds = new[] { "worker1", "worker2" }, permanentMemberIds = new[] { "worker2" }, permanentEngineerId = "worker1" } },
                groups = new[] { new { id = "group1", name = "Fixture Site", description = "Synthetic data",
                    teamAssignments = new[] { new { teamId = "team1", role = "auto", assignedOn = "2026-12-01" } },
                    members = new[] { new { personId = "worker1", role = role == "admin" ? "member" : role, assignedOn = "2026-12-01" } } } },
                events = new[] { new { id = "chat1", groupId = "group1", teamId = "team1", authorId = "worker2", kind = "chat", text = "Ready for site work", timestamp = "2026-12-01T08:00:00Z" } },
                teamNotices = Array.Empty<object>(), workEvents = Array.Empty<object>(), complaints = Array.Empty<object>(),
                workNotices = new[] { new { id = "notice1", company = "Fixture Company", location = "Fixture site", date = "2026-12-01", reportingTime = "08:00 AM", teamId = "team1", memberIds = new[] { "worker1" } } },
                attendance = new[] { new { id = "attendance1", groupId = "group1", teamId = "team1", groupName = "Fixture Site", date = "2026-12-01",
                    authorId = "worker2", isSuperseded = false, permit = new { code = "12345" },
                    present = new Dictionary<string, bool> { ["worker2"] = true }, hours = new Dictionary<string, double> { ["worker2"] = 8 },
                    rateSnapshot = new Dictionary<string, decimal> { ["worker2"] = 200 }, approvals = new Dictionary<string, object>() } },
                overtimeMultiplier = 1.5
            });
        }
        if (path.EndsWith("/appeals")) return Reply(new { appeals = Array.Empty<object>(), canSubmit = role == "member" });
        if (path.EndsWith("/availability")) return Reply(new { workers = Array.Empty<object>() });
        if (path.EndsWith("/permanent-work")) return Reply(new { permanent = Array.Empty<object>(), requests = Array.Empty<object>(), canManage = role == "engineer" });
        if (path.EndsWith("/notifications") || path.EndsWith("/notifications/sent")) return Reply(new { notifications = Array.Empty<object>(), unreadCount = 0 });
        if (path.EndsWith("/work-events")) return Reply(new { workEvents = Array.Empty<object>() });
        if (path.EndsWith("/users")) return Reply(new { users = Array.Empty<object>() });
        if (path.EndsWith("/admin/worker-rates")) return Reply(new { workers = Array.Empty<object>() });
        if (path.EndsWith("/payroll")) return Reply(new { totalGross = 1600, workers = Array.Empty<object>(), lines = Array.Empty<object>() });
        if (path.EndsWith("/inventory/items")) return Reply(new { items = Array.Empty<object>() });
        if (path.EndsWith("/inventory/movements")) return Reply(new { movements = Array.Empty<object>() });
        if (path.EndsWith("/inventory/issues/open")) return Reply(new { issues = Array.Empty<object>() });
        if (path.EndsWith("/inventory/suppliers")) return Reply(new { suppliers = Array.Empty<object>() });
        throw new InvalidOperationException("Unmapped UI fixture request: " + path);
    }
    private static HttpResponseMessage Reply(object content) => new(HttpStatusCode.OK)
    { Content = new StringContent(JsonSerializer.Serialize(content), Encoding.UTF8, "application/json") };
    // Use one concrete record type for all fixture people.
    private SmokePerson User() => new("worker1", "Fixture " + role, role, role == "admin" ? "member" : role, role == "admin", true, false, 220);
    private sealed record SmokePerson(string id, string name, string username, string requestedRole, bool isAdmin, bool isActive, bool isDeleted, decimal hourlyRate);
}
