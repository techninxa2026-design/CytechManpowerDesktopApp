# Cytech Manpower Desktop 1.1.1

**Same actual Cytech Manpower web interface, packaged as a Windows .NET application.**

The prior independently implemented desktop prototype has been retired from the active build. It reproduced only part of the portal and its theme differed. This release uses .NET 10 WPF with Microsoft Edge WebView2 to render the canonical `https://cytechbd.com/manpower` directly, without injecting UI, changing CSS, or reproducing backend logic. The actual portal owns login, corporate admin, group/team roles, forms, Work Events, OCR, alerts, payroll, reports, inventory, suppliers, deletions and all future web features.

## Install (Windows 10/11 x64)

1. Download a verified signed production `CytechManpower-Setup-win-x64.exe` when available; unsigned previews are explicitly labeled in [Releases](https://github.com/techninxa2026-design/CytechManpowerDesktopApp/releases), verify SHA-256, and run it. Or extract the portable ZIP and launch `CytechManpower.exe`.
2. The desktop app opens the original Manpower portal in its own maximized window, with the actual logo and no browser address bar. The installer is per-user. Unsigned preview setup and app are not code-signed; verify the published checksum. Trusted production signing is documented in [production-signing.md](docs/production-signing.md).
3. Find Cytech Manpower in the Windows Start menu or Search; right-click its shortcut or running taskbar icon and choose Pin to taskbar. The installed app appears in Windows Settings > Apps.
4. If the Microsoft WebView2 Runtime is absent, the app offers to launch the bundled Microsoft-signed online installer. Internet is required.
5. Sign in exactly as you do on the web. Corporate site administrator sign-in is also supported through the portal link. Nothing is duplicated into a local database.

## Desktop integration

- Original navy/orange and DM Sans/Manrope web design, exact live stylesheet chain and logo, including all role-specific layouts.
- The application/taskbar icon is derived from the original web logo.
- Ordinary website navigation and forms, file selection/upload, protected media and downloads use the same web session.
- Reports and attachments that open a new window remain inside the desktop application with the shared profile.
- Web print commands and Ctrl+P use the WebView2 print UI; Windows PDF and physical printers are supported.
- F5/Ctrl+R reloads; Ctrl+Shift+H returns to Manpower. Native fallback screens use the web palette and actual logo.
- External user-initiated HTTP(S) links open in the default system browser. Non-HTTPS or non-Cytech top-level destinations are blocked inside the app. TLS validation is not bypassed. No host-object or web-message bridge; password autofill is disabled.
- The WebView2 profile is stored under the signed-in Windows user's local app data. Sign out normally on shared computers.

## Build and validation

```powershell
dotnet build src/Cytech.Manpower.Desktop/Cytech.Manpower.Desktop.csproj -c Release
dotnet run --project tests/Cytech.Manpower.ContractTests/Cytech.Manpower.ContractTests.csproj -c Release
dotnet publish src/Cytech.Manpower.Desktop/Cytech.Manpower.Desktop.csproj -c Release -r win-x64 --self-contained true -o artifacts/CytechManpower
```

CI verifies the original logo hash, the navigation policy, compilation, actual WebView2 rendering of the original login/register markup and stylesheet snapshots, password visibility, protected-origin popup, PDF creation, file download and rejection of unexpected navigation. It compiles the installer, installs it on the runner and repeats the deterministic desktop smoke. A separate read-only check attempts the deployed login/register without submitting data; its actual result is included in release validation.txt. The application's fixture mode is isolated from the network and is only for CI. The production mode never uses these snapshots.

Web source baseline: `techninxa2026-design/techninxa_web@8b52f93adf83ce093cf47015751e4661befde8c9`. Logo blob `535cbb19d0dcbcfa9db367d89bc83833e63d0e37`. Actual deployed screens are loaded at runtime, so later web changes appear automatically. The existing backend CI covers web role workflows; no production credentials or destructive acceptance tests are run by desktop CI. The portal must be reachable for all functionality, and authenticated live acceptance remains to be verified by a real authorized user.

The app uses the Microsoft WebView2 Evergreen Runtime rather than a version-pinned browser, which receives security updates from Microsoft. See https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution.
