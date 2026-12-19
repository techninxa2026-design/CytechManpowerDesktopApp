using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows;
using Cytech.Manpower.Core;
using Microsoft.Web.WebView2.Core;

namespace Cytech.Manpower.Desktop;

public sealed partial class PortalWindow
{
    private string? fixtureDownloadPath;
    private const string FixtureWorkspace = """
        <!doctype html><html lang="en"><head><meta charset="utf-8"><title>Desktop transport fixture</title>
        <link rel="stylesheet" href="/css/manpower.css"><link rel="stylesheet" href="/css/manpower-design.css"></head>
        <body><img src="/assets/cytechlogo.jpg" alt="Cytech"><h1>Desktop transport fixture</h1>
        <a id="report" href="/manpower/fixture/report" target="_blank">Open report</a>
        <a id="attachment" href="/manpower/fixture/download" download>Download attachment</a>
        <input id="permit" type="file" accept="image/*"><a id="return" href="/manpower/login">Return to login</a>
        </body></html>
        """;
    private static byte[] ResourceBytes(string name)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith(".Fixture." + name, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var buffer = new MemoryStream(); stream.CopyTo(buffer); return buffer.ToArray();
    }
    private static byte[] ExactLogo()
    {
        var res = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/cytechlogo.jpg"))!;
        using var stream = res.Stream;
        using var buffer = new MemoryStream(); stream.CopyTo(buffer); return buffer.ToArray();
    }

    private void InstallFixture(CoreWebView2 core)
    {
        // All fixture requests are intercepted, including external fonts, so tests never send credentials or writes to production.
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri) || !PortalPolicy.IsPortal(e.Request.Uri))
            {
                e.Response = environment!.CreateWebResourceResponse(new MemoryStream(), 403, "Fixture network blocked", "Content-Type: text/plain");
                return;
            }
            var path = uri.AbsolutePath;
            byte[] content;
            string type;
            string extraHeaders = "";
            if (path is "/manpower" or "/manpower/login")
            { content = ResourceBytes("login.html"); type = "text/html; charset=utf-8"; }
            else if (path == "/manpower/register")
            { content = ResourceBytes("register.html"); type = "text/html; charset=utf-8"; }
            else if (path == "/assets/cytechlogo.jpg")
            { content = ExactLogo(); type = "image/jpeg"; }
            else if (path is "/css/manpower.css" or "/css/manpower-refinement.css" or "/css/manpower-design.css")
            { content = ResourceBytes(Path.GetFileName(path)); type = "text/css; charset=utf-8"; }
            else if (path == "/js/manpower-auth.js")
            { content = ResourceBytes("manpower-auth.js"); type = "application/javascript; charset=utf-8"; }
            else if (path == "/manpower/fixture")
            { content = Encoding.UTF8.GetBytes(FixtureWorkspace); type = "text/html; charset=utf-8"; }
            else if (path == "/manpower/fixture/report")
            { content = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>Attendance report fixture</title></head><body><h1>Attendance report</h1><p>Fixture only</p></body></html>"); type = "text/html; charset=utf-8"; }
            else if (path == "/manpower/fixture/download")
            {
                content = Encoding.UTF8.GetBytes("CYTECH fixture attachment");
                type = "application/octet-stream"; extraHeaders = "\r\nContent-Disposition: attachment; filename=fixture.txt";
            }
            else
            {
                e.Response = environment!.CreateWebResourceResponse(new MemoryStream(), 404, "Fixture resource unavailable", "Content-Type: text/plain");
                return;
            }
            e.Response = environment!.CreateWebResourceResponse(new MemoryStream(content), 200, "OK",
                "Content-Type: " + type + extraHeaders + "\r\nCache-Control: no-store");
        };
        core.DownloadStarting += (_, e) =>
        {
            Directory.CreateDirectory(smokeFolder!);
            fixtureDownloadPath = Path.Combine(smokeFolder!, "fixture-download.txt");
            e.ResultFilePath = fixtureDownloadPath;
            e.Handled = true;
        };
    }

    private async Task GoAndWait(string uri)
    {
        initialNavigation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        web.CoreWebView2.Navigate(uri);
        await initialNavigation.Task.WaitAsync(TimeSpan.FromSeconds(35));
        initialNavigation = null;
    }
    private static void Assert(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    private async Task<bool> CheckScript(string script)
    {
        var result = await web.CoreWebView2.ExecuteScriptAsync(script);
        return result == "true";
    }
    private static async Task Until(Func<bool> predicate, string detail, int seconds = 20)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (!predicate() && DateTime.UtcNow < end) await Task.Delay(100);
        Assert(predicate(), detail);
    }

    public async Task RunSmokeAsync()
    {
        await GoAndWait(PortalPolicy.LoginUrl);
        Assert(PortalPolicy.IsPortal(web.CoreWebView2.Source), "Login navigated away from the official Cytech origin.");
        Assert(await CheckScript("Boolean(document.querySelector('form[action=\"/manpower/login\"] input[name=username]') && document.querySelector('input[name=password]'))"),
            "The actual Manpower login form is not rendered.");
        Assert(await CheckScript("Boolean([...document.images].some(x => x.src.endsWith('/assets/cytechlogo.jpg') && x.complete && x.naturalWidth > 0))"),
            "The actual Cytech web logo did not load.");
        Assert(await CheckScript("getComputedStyle(document.documentElement).getPropertyValue('--mm-navy').trim() === '#0b263d' && getComputedStyle(document.documentElement).getPropertyValue('--mm-orange').trim() === '#ec4d1c'"),
            "The portal's actual navy and orange design stylesheet did not load.");
        Assert(await CheckScript("Boolean([...document.querySelectorAll('link[rel=stylesheet]')].some(x=>x.href.includes('/css/manpower-design.css')))"),
            "The authoritative design stylesheet is missing.");
        if (smoke == SmokeMode.Fixture)
        {
            Assert(await CheckScript("(() => {let t=document.querySelector('[data-mm-password-toggle]'); t.click(); return document.querySelector('input[name=password]').type==='text';})()"),
                "The actual web password visibility control is not functioning.");
        }
        await GoAndWait(PortalPolicy.RegisterUrl);
        Assert(await CheckScript("Boolean(document.querySelector('form[action=\"/manpower/register\"]'))"),
            "The actual registration page is not rendered.");
        if (smoke == SmokeMode.Live) return; // Read-only production smoke: never submit accounts or credentials.
        await GoAndWait(PortalPolicy.PortalUrl + "/fixture");
        Assert(await CheckScript("Boolean(document.querySelector('input[type=file]'))"), "The native upload input is missing.");
        await web.CoreWebView2.ExecuteScriptAsync("document.getElementById('report').click()");
        await Until(() => children.Count == 1 && children[0].initialized, "An authenticated portal popup did not open in a child desktop window.");
        await Until(() => children[0].web.CoreWebView2.Source?.EndsWith("/manpower/fixture/report") == true, "The child report did not navigate to the expected page.");
        var pdf = Path.Combine(smokeFolder!, "attendance-fixture.pdf");
        Assert(await children[0].web.CoreWebView2.PrintToPdfAsync(pdf), "Desktop report could not print to PDF.");
        Assert(File.Exists(pdf) && new FileInfo(pdf).Length > 100, "Printed PDF is empty.");
        children[0].Close();
        await web.CoreWebView2.ExecuteScriptAsync("document.getElementById('attachment').click()");
        await Until(() => fixtureDownloadPath != null && File.Exists(fixtureDownloadPath) && new FileInfo(fixtureDownloadPath).Length == Encoding.UTF8.GetByteCount("CYTECH fixture attachment"), "Authenticated file download did not complete.");
        Assert(await File.ReadAllTextAsync(fixtureDownloadPath!) == "CYTECH fixture attachment", "Downloaded bytes were altered.");
        var prior = externalBlocked;
        web.CoreWebView2.Navigate("https://example.org/not-cytech");
        await Until(() => externalBlocked > prior, "Navigation guard did not block an untrusted origin.");
        Assert(PortalPolicy.IsPortal(web.CoreWebView2.Source), "Untrusted page was loaded inside the app.");
        await GoAndWait(PortalPolicy.LoginUrl);
        Assert(await CheckScript("Boolean(document.querySelector('input[name=username]'))"), "Return to login did not work.");
    }
}
