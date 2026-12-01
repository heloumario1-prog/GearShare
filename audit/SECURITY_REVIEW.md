# GearShare — Security Review

Date: 2026-12-01. Branch: `feature/final-audit-ui`. Scope: both MVC apps, contracts, Docker setup, browser behaviour of the running stack.
Method: code inspection plus executed tests (Admin HTTP tests, Client reflection guard tests, Playwright `security.spec.js`, `notifications.spec.js`, `smoke.spec.js`). Results marked "verified" were executed; "reviewed" means code inspection only.

## Summary

No critical or high-severity issue remains open. One medium gap (no Customer role on the Client) was fixed. Remaining items are hardening points for a production deployment, which is outside this project's scope.

## Findings

| ID | Area | Finding | Severity | Status | Evidence |
| --- | --- | --- | --- | --- | --- |
| S-01 | Authorization (Client) | Every Client page only required a signed-in user; there was no Customer role, unlike the PDF requirement. | Medium | **Fixed** (`720415c`): Customer role, `CustomerUserManager` assigns it at registration, seeder backfills existing accounts, all non-public controllers and `/hubs/rentals` require it. | `CustomerAuthorizationTests` (12), E2E-AUTH-02, container log "Assigned the Customer role to 3 existing account(s)" |
| S-02 | Authorization (Admin) | Role checks on every controller; Admin-only on catalogue writes, maintenance scheduling, staff management; Reports Admin+Manager. | — | Verified | Admin `HttpTests` (401/403 matrix), E2E-SEC-01 with real Staff and Manager sign-ins |
| S-03 | Ownership | Client queries filter by the signed-in customer id (inquiries, notifications, bookings). | — | Verified | E2E-SEC-02 (404 on another customer's inquiry), E2E-NOTIF-06 (404 on another customer's notification) |
| S-04 | CSRF | `[ValidateAntiForgeryToken]` on every POST in both apps; per-app antiforgery cookie names. | — | Verified | E2E-SEC-03 (400 without token), Admin HTTP tests |
| S-05 | Cookie isolation | Distinct auth, antiforgery, TempData and Data Protection application names per app; keys persisted in separate volumes. | — | Verified | E2E-AUTH-03 |
| S-06 | Session revocation | Admin re-validates security stamps on every request, so disabling a staff account (LockoutEnd = max) ends existing sessions. | — | Reviewed | `Program.cs` (`ValidationInterval = Zero`), `StaffController` |
| S-07 | Brute force | Admin login uses `lockoutOnFailure: true`. The Client uses the default Identity UI login, which does not lock out. | Low | Open (accepted) | `Areas/Identity/Pages/Account/Login.cshtml.cs` (Admin) |
| S-08 | Registration | Admin public registration returns 404. Client confirmation uses Identity's on-screen link because no email sender is configured. Fine for a demo; a real deployment needs an email sender. | Low | Accepted for demo | Smoke tests |
| S-09 | Output encoding | Razor encodes all model output; no `Html.Raw`. JavaScript updates copy HTML only from same-origin, server-rendered responses; notification toasts use `textContent`. | — | Verified | E2E-SEC-04 (`<img onerror>` in a customer name rendered as text, no script ran) |
| S-10 | SQL injection | EF Core LINQ everywhere; the one raw statement (`MarkAll`) uses `ExecuteSqlInterpolatedAsync` (parameterised). | — | Reviewed | `Admin/Controllers/NotificationsController.cs` |
| S-11 | Input validation | Server-side validation on equipment (SKU uniqueness, price, stock), categories, staff, inquiries (dates, quantities), cancellation reasons (≤1000). Database check constraints back them up. | — | Verified | E2E-SEC-05 with client-side checks bypassed; Admin `StockTests` |
| S-12 | Message validation | Consumers check envelope type vs routing key, schema version, totals and state transitions; invalid messages go to the dead-letter queue. Client now bounds retries for persistent failures. | Medium (was) | **Fixed** (`3518560`) | `ClientInboxRetryPolicyTests`, `InboxFailurePolicyTests` |
| S-13 | Secrets | `.env` is Git-ignored and has never been committed. Compose reads secrets from `.env`. No hard-coded password or API key in tracked source (search over `*.cs`, `*.json`, `*.yaml`). The Gemini key is sent in the `x-goog-api-key` header, never in a URL or log. | — | Verified | `git ls-files`, `git log --all -- .env`, code search |
| S-14 | Config hygiene | `GearShare.Admin/appsettings.json` keeps `guest` RabbitMQ defaults and an unused LocalDB connection string. Docker overrides them; not a leak, but misleading. | Low | Open | appsettings.json |
| S-15 | Error exposure | Containers run in `Development`, so an unhandled exception would show the developer exception page and the migrations endpoint is active. Tested error paths (bad ids, unknown ids) return 400/404 without stack traces. | Low (demo) | Open — documented; set `ASPNETCORE_ENVIRONMENT=Production` outside the demo (note: the dummy payment and test-reservation pages are deliberately Development-only) | E2E-SEC-06 |
| S-16 | Health endpoint | `/health` is anonymous and returns only `Healthy`/`Degraded`/`Unhealthy`, no details or connection data. | — | Verified | `Health_endpoint_is_anonymous_and_reports_status_only`, E2E-INF |
| S-17 | Transport | Apps listen on HTTP inside Docker and are published only on `127.0.0.1`. HTTPS redirection is configured but there is no HTTPS port in the container. Acceptable locally; production needs TLS termination. | Low | Accepted for demo | compose.yaml |
| S-18 | Dev-only endpoints | Dummy payments and test reservation creation return 404 outside Development. `CatalogSyncController.Request` (manual full catalogue sync) is reachable by any customer in Development; it only writes an Outbox message. | Low | Accepted for demo | Admin HTTP tests; code review |
| S-19 | Concurrency | Serializable transactions and row versions protect stock and decisions; Admin tests run real two-connection SQL races. | — | Verified | Admin `StockTests` race cases (pass) |
| S-20 | Third-party scripts | jQuery, Bootstrap, SignalR and Chart.js are served from the apps' own `wwwroot`; no CDN at runtime. | — | Verified | E2E-INF-assets, `ReportsHttpTests` (no `cdn.` in reports HTML) |

## Recommendations before any real deployment (outside project scope)

1. Run with `ASPNETCORE_ENVIRONMENT=Production` behind HTTPS.
2. Configure an email sender and enable lockout on the Client login.
3. Remove the leftover `appsettings.json` defaults (S-14).
4. Replace the dummy payment gateway with a real provider in test mode.
