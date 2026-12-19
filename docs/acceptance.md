# Web-parity acceptance

The desktop renders the original live website, not a copied or reconstructed set of app screens. No backend source, SQL, API permissions or production records are changed.

## Automated desktop gate
- Verify the exact web source logo SHA-256.
- Build .NET Windows x64 and run navigation/security policy tests.
- Test isolated Chromium WebView2 with original web login and registration markup, CSS and JS snapshot: login controls, brand logo, design variables, password visibility, register form, file-picker input, report child window, PDF generation, legal download, cross-origin navigation denial and return to login.
- Compile Windows installer, install into a clean runner directory, run the exact same tests on the installed app.
- Attempt read-only real deployed login/register smoke. The outcome is reported; server/network downtime does not make the installed host invalid.

## Live role acceptance (authorized test accounts)
Use approved staging/test accounts. Do not delete live business records for testing.

| Role/area | Verify inside the desktop window |
|---|---|
| All | Existing login, registration, corporate admin link, logo, theme, menu layout, profile, logout |
| Admin | Team setup, group team links, users/permissions/password reset, public notices, appeals, payroll/daily printing, rates, stock, suppliers, announcements |
| Engineer | Issue submission, assigned attendance approval, first approval of appeal, permanent-worker permission, public notices |
| Supervisor | Team chat, notices, Work Events including attachment, end date, attendance OCR, issue resolution |
| Member | Assigned chat, notice and attendance visibility, appeal submit/cancel, notifications |
| Attachments | Upload permit, download/open document, popout report, print to PDF |
| Shared data | Desktop mutation appears on actual web and Android as permitted |
| Error handling | Offline server, invalid session, role access denial, retry, install without preinstalled WebView2 |

The complete web workflows are the same server pages and services as the browser. Passing deterministic desktop tests does not prove all production accounts or every physical Windows configuration.
