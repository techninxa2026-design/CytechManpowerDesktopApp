# Cytech Manpower Desktop

Native Windows desktop client for Cytech Engineering Manpower. Uses .NET 10 / WPF and the existing HTTPS Manpower API at `https://cytechbd.com/api/v1/manpower/`. Web, Android and desktop share the server's SQL state. The desktop never connects directly to SQL and never embeds credentials.

## Launch

Download the verified Windows x64 ZIP from [Releases](https://github.com/techninxa2026-design/CytechManpowerDesktopApp/releases), extract the entire folder, and run `CytechManpower.exe`. The package is self-contained; a separately installed .NET runtime is not required. The executable is unsigned until a code-signing certificate is configured. Verify the corresponding SHA-256 file; Windows may show its unknown-publisher warning.

Sign in with an existing **Manpower** worker or Manpower Admin username and password, not the separate corporate website administrator login. The app requires network access. Admin privileges are still granted on the corporate website. Registration requests a role and does not grant group permissions.

## Developer commands (Windows PowerShell, .NET 10 SDK)

```powershell
git clone https://github.com/techninxa2026-design/CytechManpowerDesktopApp.git
cd CytechManpowerDesktopApp
dotnet build src/Cytech.Manpower.Desktop/Cytech.Manpower.Desktop.csproj -c Release
dotnet run --project tests/Cytech.Manpower.ContractTests/Cytech.Manpower.ContractTests.csproj -c Release
dotnet run --project src/Cytech.Manpower.Desktop/Cytech.Manpower.Desktop.csproj
dotnet publish src/Cytech.Manpower.Desktop/Cytech.Manpower.Desktop.csproj -c Release -r win-x64 --self-contained true -o artifacts/CytechManpower
```

## Scope

- Role-aware overview, profile, registration, login and logout.
- Group and team directory, team links and legacy scoped assignments, chat polling, team notices, Work Events and secure document transfer, issue tracking, team roster.
- Server OCR scan + five-digit confirmation, attendance publication, history, permit download, engineer approvals, daily report printing and CSV exports.
- Public work notices, worker availability, two-stage member appeals, permanent-worker approval requests.
- Shared notification inbox, read receipts, announcement sending, sent metrics, group/team/work-event navigation and foreground polling.
- User management, safe password reset, team membership and permanent ownership, hourly rates, OT policy, monthly server-calculated payroll and reports.
- Stock overview, item register and suppliers, protected media, stock receipts/issues/corrections/reconciliation, archive/restore and supplier movement history.
- Explicit confirmed destructive actions; backend authorization and transactions remain authoritative.

## Known API boundaries

The backend revision inspected was `8b52f93adf83ce093cf47015751e4661befde8c9` of `techninxa2026-design/techninxa_web`. The desktop is an API client, not a replacement server. Corporate admin grants and corporate website administration remain web-only. The bootstrap endpoint caps history; payroll is fetched from its dedicated endpoint. Desktop offers print via the installed Windows print/PDF driver and CSV, not server-generated signed payslips. The foreground notification polling shares the existing durable inbox; native OS push is not enabled (Firebase registration is Android-specific). No offline writes or automatic retries of non-idempotent operations. Stock retries with identical input preserve their request ID within the current sign-in session; after restarting, check the server ledger before resubmitting. No production account or live workforce data is used in CI.

## Validation

The Windows CI builds, runs fake-transport contract tests without touching the production backend, publishes win-x64, renders the native WPF screens for four roles using an isolated fixture, and packages a portable ZIP. A verified main push also publishes a GitHub release. Production acceptance requires authorized test accounts for each role, preferably in a staging environment; see [acceptance checklist](docs/acceptance.md).
