using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Cytech.Manpower.Core;

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
static JsonElement Parse(string s)
{
    using var doc = JsonDocument.Parse(s);
    return doc.RootElement.Clone();
}
var fake = new FakeHandler();
using var api = new ApiClient(fake, new Uri("https://test.example/api/v1/manpower/"));
await api.RegisterAsync("Test Worker", "worker", "Test-pass", "engineer");
Check(fake.LastMethod == HttpMethod.Post && fake.LastBody.Contains("\"role\":\"engineer\"") && fake.LastToken == null, "registration sends requested role anonymously");
var user = await api.LoginAsync("test", "test-password");
Check(user.S("id") == "p1" && api.SignedIn && fake.LastToken == null, "sign-in reads token, no anonymous Authorization");
await api.GetAsync("bootstrap");
Check(fake.LastToken == "session-token" && fake.LastPath.EndsWith("/bootstrap"), "protected request sends bearer");
await api.PostAsync("groups/g/messages", new { text = "hello", teamId = "t" });
Check(fake.LastBody.Contains("\"teamId\":\"t\"") && fake.LastBody.Contains("hello"), "team chat contract includes team ID");
await api.DeleteAsync("groups/g", new { confirmation = "Group A" });
Check(fake.LastMethod == HttpMethod.Delete && fake.LastBody.Contains("Group A"), "group hard delete includes exact typed confirmation");
var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
try
{
    await File.WriteAllTextAsync(path, "%PDF-1.4 test");
    await api.MultipartAsync(HttpMethod.Post, "groups/g/teams/t/work-events",
        new Dictionary<string,string> { ["title"] = "Event", ["memberIdsJson"] = "[\"p1\"]" }, [new Upload("document", path)]);
    Check(fake.LastContentType.StartsWith("multipart/form-data") && fake.LastBody.Contains("memberIdsJson") && fake.LastBody.Contains("document"),
        "work-event multipart carries roster and protected attachment");
}
finally { File.Delete(path); }
var download = await api.DownloadAsync("attendance/a/permit");
Check(download.Bytes.Length == 3 && download.Filename == "permit.png", "authenticated binary download");
var calls = fake.Calls;
try { await api.GetAsync("https://evil.example/stolen"); throw new Exception("route accepted absolute URL"); }
catch (ArgumentException) { Check(fake.Calls == calls, "external URL cannot receive bearer"); }
try { await api.GetAsync("../outside"); throw new Exception("route accepted traversal"); }
catch (ArgumentException) { Check(fake.Calls == calls, "path traversal blocked before transport"); }
try { await api.GetAsync("conflict"); throw new Exception("conflict was not surfaced"); }
catch (ApiException ex) { Check(ex.Status == HttpStatusCode.Conflict && ex.Message == "Refresh before saving.", "server conflict detail surfaced"); }
var state = new Workspace();
state.Update(Parse("""
{"currentUserId":"p1","user":{"id":"p1","requestedRole":"engineer","isAdmin":false},
"people":[{"id":"p1","name":"One","isActive":true},{"id":"p2","name":"Two","isActive":true}],
"teams":[{"id":"t1","memberIds":["p1"]},{"id":"t2","memberIds":["p2"]}],
"groups":[{"id":"g","teamAssignments":[{"teamId":"t1","role":"auto"},{"teamId":"t2","role":"supervisor"}],"members":[{"personId":"p1","role":"engineer"}]}]}
"""));
Check(state.Role(state.Group("g"),"t1") == "engineer", "auto role resolves to registered role in assigned team");
Check(state.Role(state.Group("g"),"t2") == "", "another team's role is not inherited");
Check(state.Role(state.Group("g"),"") == "", "group union cannot grant a team workspace");
Check(state.Members(state.Group("g"),"t1").SequenceEqual(["p1"]), "attendance roster is team scoped");
Check(state.HasEngineer && state.CanSchedule && !state.Admin, "non-admin engineer navigation");
try { await api.GetAsync("expired"); throw new Exception("expired session accepted"); }
catch (ApiException ex) { Check(ex.Status == HttpStatusCode.Unauthorized && !api.SignedIn, "401 clears session"); }
await api.LoginAsync("test", "test-password");
await api.LogoutAsync();
Check(!api.SignedIn && fake.LastPath.EndsWith("/auth/logout"), "logout revokes server session and clears token");
Console.WriteLine("All desktop contract checks passed.");

sealed class FakeHandler : HttpMessageHandler
{
    public string LastPath = "", LastBody = "", LastContentType = "";
    public string? LastToken;
    public HttpMethod? LastMethod;
    public int Calls;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Calls++;
        LastPath = request.RequestUri!.AbsolutePath;
        LastMethod = request.Method;
        LastToken = request.Headers.Authorization?.Parameter;
        LastContentType = request.Content?.Headers.ContentType?.ToString() ?? "";
        LastBody = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
        if (LastPath.EndsWith("/auth/login")) return Respond(HttpStatusCode.OK, """{"token":"session-token","user":{"id":"p1"}}""");
        if (LastPath.EndsWith("/auth/logout") || request.Method == HttpMethod.Delete) return new HttpResponseMessage(HttpStatusCode.NoContent);
        if (LastPath.EndsWith("/expired")) return Respond(HttpStatusCode.Unauthorized, "{}");
        if (LastPath.EndsWith("/conflict")) return Respond(HttpStatusCode.Conflict, """{"error":"Refresh before saving."}""");
        if (LastPath.EndsWith("/permit"))
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1,2,3]) };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "permit.png" };
            return response;
        }
        return Respond(HttpStatusCode.OK, "{}");
    }
    private static HttpResponseMessage Respond(HttpStatusCode status, string value) => new(status)
    { Content = new StringContent(value, Encoding.UTF8, "application/json") };
}
