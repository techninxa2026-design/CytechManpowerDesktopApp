# Desktop acceptance checklist

Baseline backend: techninxa_web main 8b52f93. Existing API contracts are authoritative.
Use a staging or isolated database with test accounts, not real records. Do not run destructive tests on production.

| Area | Acceptance |
|---|---|
| Authentication | Valid worker and admin login, invalid credentials, registration request, revoked token and logout, no password/token in logs |
| Team boundaries | Admin links two teams; member and supervisor see only their own team; direct forged cross-team API request is denied |
| Chat and notices | Send chat from desktop, see in Android/web and vice versa; polling updates conversation; team notices scoped |
| Work events | Schedule with selected roster and document, verify all team recipients and private document authorization, planned end restriction, manual finish |
| Attendance | Scan readable permit, reject mismatched OCR, all active members included, 8h/9h/absent, engineer approval, correction supersedes old report |
| Accounts | Set hourly rates, select OT multiplier, monthly totals match API/web, filter group, print to PDF and export CSV |
| Scheduling | Public notice date conflicts and approved leave blocked, two-stage appeal, member cancel, outside permanent-worker consent and one-time approval |
| Inventory | Create supplier, product and photo, receive/issue/correct/settle, prevent invalid quantities, row-version conflict, archive and restore |
| Notifications | New events reach shared inbox; unread/read state, deep link to related Team and event, send scoped announcement |
| Permanent deletion | Confirm admin-only group/team record deletion, verify SQL child cleanup through backend; reject non-admin writes; attendance payroll impact |
| Accessibility | Resize 940x620 and 1920x1080, keyboard navigation, focus and readable controls at 100%/150% scaling |
| Distribution | Extract self-contained ZIP, start app on clean Windows x64, verify checksum; test corporate endpoint over HTTPS |

Automated contract tests use a fake HTTP handler only. They validate serialization, protected routes, binary/multipart transport, role boundaries and session lifecycle, not the live backend.
