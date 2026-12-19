using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text;

namespace Cytech.Manpower.Core;

public sealed class ApiException(HttpStatusCode status, string message) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
}

public sealed record Upload(string Field, string Path);
public sealed record Download(byte[] Bytes, string Filename, string MediaType);

public sealed class ApiClient : IDisposable
{
    public static readonly Uri Production = new("https://cytechbd.com/api/v1/manpower/");
    private readonly HttpClient http;
    private readonly Uri root;
    public bool SignedIn => token is not null;
    private string? token;

    public ApiClient(HttpMessageHandler? handler = null, Uri? baseUri = null)
    {
        root = baseUri ?? Production;
        if (root.Scheme != "https" || !root.AbsoluteUri.EndsWith("/", StringComparison.Ordinal))
            throw new ArgumentException("The API must use HTTPS and a trailing slash.");
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(90) };
    }

    private Uri Route(string route)
    {
        // Do not forward credentials to a URL supplied by the server or user.
        if (string.IsNullOrWhiteSpace(route) || route.StartsWith('/') || route.Contains('\\')
            || Uri.TryCreate(route, UriKind.Absolute, out _) || route.Contains(".."))
            throw new ArgumentException("Invalid relative API route.");
        var url = new Uri(root, route);
        if (!root.IsBaseOf(url)) throw new ArgumentException("Invalid API route.");
        return url;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string route,
        HttpContent? body, bool anonymous, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, Route(route)) { Content = body };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!anonymous)
        {
            if (token is null) throw new ApiException(HttpStatusCode.Unauthorized, "Sign in first.");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.IsSuccessStatusCode) return response;
        using (response)
        {
            var message = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => anonymous ? "Invalid username or password." : "Your session expired or was revoked. Sign in again.",
                HttpStatusCode.Forbidden => "You do not have permission for this action.",
                HttpStatusCode.Conflict => "The record changed or conflicts with another record. Refresh and try again.",
                HttpStatusCode.TooManyRequests => "Too many requests. Please wait a minute.",
                HttpStatusCode.NotFound => "The record no longer exists or the endpoint is unavailable.",
                _ => $"Server request failed ({(int)response.StatusCode})."
            };
            try
            {
                if (response.Content.Headers.ContentLength is not > 65536)
                {
                    var raw = await response.Content.ReadAsStringAsync(ct);
                    using var json = JsonDocument.Parse(raw);
                    var error = json.RootElement.S("error");
                    if (string.IsNullOrWhiteSpace(error)) error = json.RootElement.S("detail");
                    if (!string.IsNullOrWhiteSpace(error) && error.Length <= 1000) message = error;
                }
            }
            catch (JsonException) { }
            if (response.StatusCode == HttpStatusCode.Unauthorized && !anonymous) token = null;
            throw new ApiException(response.StatusCode, message);
        }
    }

    private async Task<JsonElement> JsonAsync(HttpMethod method, string route,
        HttpContent? body = null, bool anonymous = false, CancellationToken ct = default)
    {
        using var response = await SendAsync(method, route, body, anonymous, ct);
        if (response.StatusCode == HttpStatusCode.NoContent || response.Content.Headers.ContentLength == 0)
            return default;
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return doc.RootElement.Clone();
    }
    public async Task<JsonElement> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        token = null;
        var data = await JsonAsync(HttpMethod.Post, "auth/login", JsonContent.Create(new { username, password }), true, ct);
        var issued = data.S("token");
        if (string.IsNullOrWhiteSpace(issued)) throw new InvalidOperationException("The server did not return a valid session.");
        token = issued;
        return data.P("user");
    }
    public Task<JsonElement> RegisterAsync(string name, string username, string password, string role, CancellationToken ct = default) =>
        JsonAsync(HttpMethod.Post, "auth/register", JsonContent.Create(new { name, username, password, role }), true, ct);
    public async Task LogoutAsync()
    {
        try { if (SignedIn) await JsonAsync(HttpMethod.Post, "auth/logout"); }
        finally { token = null; }
    }
    public void ClearSession() => token = null;
    public Task<JsonElement> GetAsync(string route, CancellationToken ct = default) => JsonAsync(HttpMethod.Get, route, ct: ct);
    public Task<JsonElement> PostAsync(string route, object? body = null, CancellationToken ct = default) =>
        JsonAsync(HttpMethod.Post, route, body is null ? null : JsonContent.Create(body), ct: ct);
    public Task<JsonElement> PutAsync(string route, object body, CancellationToken ct = default) =>
        JsonAsync(HttpMethod.Put, route, JsonContent.Create(body), ct: ct);
    public Task<JsonElement> DeleteAsync(string route, object? body = null, CancellationToken ct = default) =>
        JsonAsync(HttpMethod.Delete, route, body is null ? null : JsonContent.Create(body), ct: ct);

    public async Task<JsonElement> MultipartAsync(HttpMethod method, string route, IReadOnlyDictionary<string, string> fields,
        IEnumerable<Upload> files, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (key, value) in fields) form.Add(new StringContent(value, Encoding.UTF8), key);
        foreach (var file in files)
        {
            if (string.IsNullOrWhiteSpace(file.Path)) continue;
            var info = new FileInfo(file.Path);
            long max = file.Field == "permit" ? 20L * 1024 * 1024 : 5L * 1024 * 1024;
            if (!info.Exists || info.Length <= 0 || info.Length > max)
                throw new InvalidOperationException($"Select a valid file under {max / 1024 / 1024} MB.");
            var part = new StreamContent(info.OpenRead());
            part.Headers.ContentType = new MediaTypeHeaderValue(info.Extension.ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".webp" => "image/webp",
                ".pdf" => "application/pdf", ".txt" => "text/plain",
                ".doc" => "application/msword", ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                _ => "application/octet-stream"
            });
            form.Add(part, file.Field, info.Name);
        }
        return await JsonAsync(method, route, form, ct: ct);
    }

    public async Task<Download> DownloadAsync(string route, CancellationToken ct = default)
    {
        using var response = await SendAsync(HttpMethod.Get, route, null, false, ct);
        const int limit = 32 * 1024 * 1024;
        if (response.Content.Headers.ContentLength > limit) throw new InvalidOperationException("Attachment is too large.");
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int n;
        while ((n = await stream.ReadAsync(buffer, ct)) > 0)
        {
            if (memory.Length + n > limit) throw new InvalidOperationException("Attachment is too large.");
            memory.Write(buffer, 0, n);
        }
        var name = response.Content.Headers.ContentDisposition?.FileNameStar ??
            response.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? "attachment";
        return new Download(memory.ToArray(), System.IO.Path.GetFileName(name),
            response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream");
    }
    public void Dispose() { token = null; http.Dispose(); }
}
