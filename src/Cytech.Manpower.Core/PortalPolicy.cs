namespace Cytech.Manpower.Core;

// The WebView is a presentation host, not a credential proxy or a second backend.
public static class PortalPolicy
{
    public const string PortalUrl = "https://cytechbd.com/manpower";
    public const string LoginUrl = "https://cytechbd.com/manpower/login";
    public const string RegisterUrl = "https://cytechbd.com/manpower/register";
    public const string LogoUrl = "https://cytechbd.com/assets/cytechlogo.jpg";

    public static bool IsPortal(string? value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.IsDefaultPort
            && string.IsNullOrEmpty(uri.UserInfo)
            && (uri.IdnHost.Equals("cytechbd.com", StringComparison.OrdinalIgnoreCase)
                || uri.IdnHost.Equals("www.cytechbd.com", StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsSafeExternal(string? value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
            string.IsNullOrEmpty(uri.UserInfo) && !IsPortal(value);
    }

    public static bool IsInternalPopup(string? value) =>
        string.Equals(value, "about:blank", StringComparison.OrdinalIgnoreCase) || IsPortal(value);

    public static bool IsSupportedDocumentNavigation(string? value)
    {
        // A portal-created blob is allowed for previews, but no other opaque or local scheme.
        if (value?.StartsWith("blob:", StringComparison.OrdinalIgnoreCase) != true) return false;
        return IsPortal(value[5..]);
    }

    public static string SafeFilename(string? value)
    {
        string name = Path.GetFileName(value ?? "");
        if (string.IsNullOrWhiteSpace(name)) name = "Cytech-document";
        foreach (char invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '_');
        return name.TrimEnd('.', ' ') is { Length: > 0 } clean ? clean : "Cytech-document";
    }
}
