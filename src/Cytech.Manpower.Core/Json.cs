using System.Globalization;
using System.Text.Json;

namespace Cytech.Manpower.Core;

public static class Json
{
    public static JsonElement P(this JsonElement x, string key) =>
        x.ValueKind == JsonValueKind.Object && x.TryGetProperty(key, out var v) ? v : default;
    public static string S(this JsonElement x, string key, string fallback = "") => x.P(key).Text(fallback);
    public static string Text(this JsonElement x, string fallback = "") => x.ValueKind switch
    {
        JsonValueKind.String => x.GetString() ?? fallback,
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => x.ToString(),
        _ => fallback
    };
    public static bool B(this JsonElement x, string key) => x.P(key).ValueKind == JsonValueKind.True;
    public static decimal D(this JsonElement x, string key) =>
        x.P(key).ValueKind == JsonValueKind.Number && x.P(key).TryGetDecimal(out var d) ? d : 0;
    public static JsonElement[] A(this JsonElement x, string? key = null)
    {
        var p = key is null ? x : x.P(key);
        return p.ValueKind == JsonValueKind.Array ? p.EnumerateArray().ToArray() : [];
    }
    public static string[] Ids(this JsonElement x, string key) => x.A(key).Select(v => v.Text()).Where(v => v != "").ToArray();
    public static bool Exists(this JsonElement x) => x.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);
    public static string Day(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Money(decimal d) => "BDT " + d.ToString("N2", CultureInfo.InvariantCulture);
    public static string Timestamp(string value)
    {
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var timestamp)
            ? timestamp.ToOffset(TimeSpan.FromHours(6)).ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture)
            : value;
    }
}

public sealed class Workspace
{
    public JsonElement Data { get; private set; }
    public void Update(JsonElement data) => Data = data;
    public JsonElement User => Data.P("user");
    public bool Admin => User.B("isAdmin");
    public string UserId => Data.S("currentUserId");
    public JsonElement[] People => Data.A("people");
    public JsonElement[] Teams => Data.A("teams");
    public JsonElement[] Groups => Data.A("groups");
    public JsonElement Person(string id) => People.FirstOrDefault(p => p.S("id") == id);
    public JsonElement Team(string id) => Teams.FirstOrDefault(p => p.S("id") == id);
    public JsonElement Group(string id) => Groups.FirstOrDefault(p => p.S("id") == id);
    public string Name(string id) => Person(id).S("name", "Former worker");
    public string TeamName(string id) => Team(id).S("name", id == "" ? "Legacy group" : "Team");
    public string GroupName(string id) => Group(id).S("name", "Group");
    public string Role(JsonElement group, string team)
    {
        if (!group.Exists()) return "";
        if (Admin) return "admin";
        if (team == "")
            return group.A("teamAssignments").Length > 0 ? "" :
                group.A("members").FirstOrDefault(m => m.S("personId") == UserId).S("role");
        var link = group.A("teamAssignments").FirstOrDefault(t => t.S("teamId") == team);
        if (!link.Exists() || !Team(team).Ids("memberIds").Contains(UserId)) return "";
        return link.S("role") == "auto" ? User.S("requestedRole", "member") : link.S("role");
    }
    public bool CanSchedule => Admin || Groups.Any(g => g.A("members").Any(m =>
        m.S("personId") == UserId && m.S("role") is "engineer" or "supervisor"));
    public bool HasEngineer => !Admin && Groups.Any(g => g.A("members").Any(m =>
        m.S("personId") == UserId && m.S("role") == "engineer") ||
        g.A("teamAssignments").Any(t => Role(g, t.S("teamId")) == "engineer"));
    public string[] Members(JsonElement group, string team) =>
        (team == "" ? group.A("members").Select(m => m.S("personId")) : Team(team).Ids("memberIds"))
        .Where(id => Person(id).Exists() && Person(id).B("isActive") && !Person(id).B("isAdmin") && !Person(id).B("isDeleted"))
        .Distinct().ToArray();
    public bool CanSee(JsonElement row, string group, string team) =>
        row.S("groupId") == group && row.S("teamId") == team;
}
