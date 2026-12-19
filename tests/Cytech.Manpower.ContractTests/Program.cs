using Cytech.Manpower.Core;

static void Assert(bool yes, string message)
{
    if (!yes) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
Assert(PortalPolicy.IsPortal(PortalPolicy.PortalUrl), "production Manpower URL allowed");
Assert(PortalPolicy.IsPortal("https://cytechbd.com/manpower?tab=accounts"), "payroll query preserved");
Assert(PortalPolicy.IsPortal("https://cytechbd.com/AdminAccess"), "corporate admin grant path preserved");
Assert(PortalPolicy.IsPortal("https://cytechbd.com/manpower/print/monthly?month=2026-12"), "actual web print routes preserved");
Assert(PortalPolicy.IsPortal("https://www.cytechbd.com/manpower"), "www canonical alias allowed");
foreach (var invalid in new[] { "http://cytechbd.com", "https://cytechbd.com.evil.example", "https://evil.example/?cytechbd.com",
    "https://cytechbd.com@evil.example", "https://evil@cytechbd.com", "https://cytechbd.com:444/", "file:///c:/test", "javascript:alert(1)", "data:text/html,hello", "" })
    Assert(!PortalPolicy.IsPortal(invalid), $"blocked in-app: {invalid}");
Assert(PortalPolicy.IsInternalPopup("about:blank") && PortalPolicy.IsInternalPopup("https://cytechbd.com/manpower/print/daily"), "same-origin report popups supported");
Assert(PortalPolicy.IsSupportedDocumentNavigation("blob:https://cytechbd.com/f7bb"), "portal-owned document blob supported");
Assert(!PortalPolicy.IsSupportedDocumentNavigation("blob:https://evil.example/file"), "foreign blob cannot navigate webview");
Assert(PortalPolicy.IsSafeExternal("https://example.org") && !PortalPolicy.IsSafeExternal("file:///c:/test"), "only HTTP(S) links can open the system browser");
Assert(PortalPolicy.SafeFilename("../report.pdf") == "report.pdf", "safe report filename");
Console.WriteLine("Portal navigation/security contract passed.");
