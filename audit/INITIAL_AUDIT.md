# GearShare — Initial Audit (Phase 1)

Date: 2026-12-01
Working branch: `feature/final-audit-ui` (created from `feature/final-requirements`, local only, not pushed)
Baseline commit: `d1e4930481d97be8e93647e7eb99d837246a8a00` — "Fix authentication cookie isolation and Docker Data Protection"
Working tree at start: clean.

No application code was changed during Phase 1. Secrets were not printed: `.env` is Git-ignored (`.gitignore:434`), not tracked, and has no history in any branch.

## 1. Requirements source

`Project Advanced-Prog CCE Proposal 2026-2027.pdf` (6 pages) was read in full. GearShare follows **Option 1 (Online Service & Back-Office)**, topic close to "Vehicle Rental Website + Fleet & Maintenance Management Panel". It is graded on the 13 Option 1 features, 4 optional bonus features, the submission items (solution, migrations, RabbitMQ setup, short documentation with architecture diagram, message catalogue and screenshots, 3–5 minute demo including an offline app) and 7 evaluation criteria.

## 2. Solution structure

| Project | Role |
| --- | --- |
| `GearShare.Client` | Customer MVC app (port 5080). 10 controllers, Identity UI, `RentalNotificationHub` (`/hubs/rentals`), `EquipmentCatalogRepository`, services for pricing, cancellation policy, Gemini, notifications; 8 inbox processors, `CatalogInboxConsumer`, `OutboxPublisher`. EF migrations in `Data/Migrations`. |
| `GearShare.Admin` | Staff MVC app (port 5081). 9 controllers (Equipment, Categories, Maintenance, Reservations, Rentals, Staff, Notifications, Reports, Home), `StaffNotificationHub` (`/hubs/staff-notifications`), `ReportingRepository`, `DashboardRepository`, booking/offer/payment/availability services, `AdminInboxConsumer`, `OutboxPublisher`, `BookingExpirationService`. EF migrations in `Data/Migrations`. |
| `GearShare.Contracts` | Shared envelope, 17 routing keys, topology constants, message records, cancellation window rules, outbox retry policy. |
| `GearShare.*.Tests` | xUnit: Admin (SQL Server + WebApplicationFactory HTTP), Client (unit + opt-in SQL race), Contracts (serialization, rules). |
| `compose.yaml` | sqlserver, rabbitmq (management), client, admin; four named volumes. |
| `scripts/` | `Initialize-DockerDatabases.ps1`, `Install-BrowserAssets.ps1`. |
| `docs/` | Docker setup, notifications, SignalR, cancellation policy, final validation, UI/UX plan. |

RabbitMQ topology: topic exchange `gearshare.events`; queues `gearshare.admin.inbox` (binding `client.#`) and `gearshare.client.inbox` (binding `admin.#`); direct DLX `gearshare.dead-letter` with `gearshare.admin.dead-letter` and `gearshare.client.dead-letter`.

Messages: Client→Admin 6 (catalog sync requested, inquiry requested, offer accepted, payment result recorded, cancellation requested, withdrawal requested). Admin→Client 11 (category/equipment upserted, sync completed, offer prepared, inquiry rejected, booking confirmed/rejected, cancellation rejected, withdrawal resolved, booking status changed, rental status changed).

## 3. Environment status (verified 17:45 UTC)

| Service | State |
| --- | --- |
| gearshare-sqlserver-1 | Up 3 h, **healthy**, 127.0.0.1:14333 |
| gearshare-rabbitmq-1 | Up 3 h, **healthy**, 127.0.0.1:5673 / 15673 |
| gearshare-client-1 | Up, no healthcheck defined; `GET /` → 200 |
| gearshare-admin-1 | Up, no healthcheck defined; `GET /` → redirect to login |
| RabbitMQ Management `:15673` | 200 |
| Admin `/Identity/Account/Register` | 404 (public registration blocked as intended) |

Tooling: .NET SDK 10.0.403, Node 24.18.0. Playwright is **not** installed in the project. The built-in browser pane is available for interactive testing.

## 4. Baseline build and tests

| Command | Result |
| --- | --- |
| `dotnet restore GearShare.slnx` | Exit 0 |
| `dotnet build GearShare.slnx --no-restore` | Exit 0, **0 warnings, 0 errors** |
| `dotnet test GearShare.slnx --no-build` | Exit 0 — **200 passed, 0 failed, 0 skipped** |

| Test project | Passed | Duration |
| --- | ---: | --- |
| GearShare.Client.Tests | 45 | 0.6 s |
| GearShare.Contracts.Tests | 28 | 1 s |
| GearShare.Admin.Tests | 127 | 2 min 46 s |

Admin tests create and drop their own `GearShare_AdminTests_<guid>` database; the fixture refuses to drop any other name. The application databases are not touched.

## 5. Confirmed issues

| ID | Area | Finding | Evidence | Severity |
| --- | --- | --- | --- | --- |
| C-01 | Requirement #1 (roles) | The Client app has **no Customer role**. Identity is registered without `AddRoles`, and every Client controller uses bare `[Authorize]`. The PDF asks for a "Customer role on the Client App". | `GearShare.Client/Program.cs` (`AddDefaultIdentity` without `.AddRoles`); grep finds no `"Customer"` or `IsInRole` in Client. | Medium (grading gap) |
| C-02 | Bonus: health checks | **No health checks** in either app (`AddHealthChecks`/`MapHealthChecks` absent), and `compose.yaml` defines no healthcheck for `client`/`admin`. `GET :5080/health` → 404. | grep; compose.yaml lines 78–159. | Medium (bonus missing) |
| C-03 | Requirement #10 (charts) | Reports "charts" are HTML `<progress>` bars inside tables; no chart library. The PDF names Chart.js as the example. | `Views/Reports/Index.cshtml` line 22. | Medium (weak against "charts") |
| C-04 | Equipment deactivation | The "Deactivate equipment" action **refuses** to deactivate equipment that has reservation/maintenance history and tells the user to use Edit → Active instead. Deactivation is non-destructive, so blocking it for history is inconsistent; the page is titled "Deactivate" but the error says "cannot be **deleted**". Items without history are deactivated, not deleted. | `EquipmentsController.cs` `DeleteConfirmed` and `AddHistoryDeletionError`; `Views/Equipments/Delete.cshtml`. | Low–Medium (UX/terminology) |
| C-05 | Reliable messaging (Client) | Client consumer requeues **every** non-JSON failure indefinitely (`requeue: true`, 5 s delay, no attempt limit). A persistently failing message (for example a domain exception) never reaches the Client DLQ and retries forever. The Admin consumer classifies failures (`InboxFailurePolicy`); the Client has no equivalent. | `CatalogInboxConsumer.cs` around lines 200–235. | Medium |
| C-06 | Tests | `BookingInboxRaceSqlServerTests` returns early and is reported as **Passed** when `GEARSHARE_TEST_SQLSERVER_CONNECTION` is unset (it was unset in the baseline run). The 45 Client passes include this non-executed test. | Test source lines 25–34. | Low (reporting accuracy) |
| C-07 | Documentation | README "Architecture" is a one-line text description; there is **no architecture diagram** and no single message catalogue table with direction/exchange/queue as the submission requirements ask. Contracts README covers part of it. | README.md, docs/. | Medium (submission item) |
| C-08 | Config hygiene | `GearShare.Admin/appsettings.json` contains a leftover, unused `ApplicationDbContext` LocalDB connection string, and `guest` RabbitMQ defaults (overridden in Docker by `.env`). Not a secret leak, but misleading. | appsettings.json. | Low |

## 6. Potential issues (need runtime or browser verification)

| ID | Area | Concern | How it will be verified |
| --- | --- | --- | --- |
| P-01 | Registration | Both apps use `RequireConfirmedAccount = true` with no email sender. Customers rely on Identity's built-in confirmation link page. Batch 2 passed, but the flow should be rechecked in the browser. | Phase 3 registration test |
| P-02 | Error exposure | Containers run with `ASPNETCORE_ENVIRONMENT=Development`, so the developer exception page and `UseMigrationsEndPoint` are active on the demo stack, which can show stack traces. | Force an error in Phase 3; record in SECURITY_REVIEW |
| P-03 | Legacy code | Client contains an older `Reservation` entity/`ReservationsController`/view and an unused `DemoEquipmentCatalogService` alongside the newer booking model. May show stale data or confuse examiners. | Check navigation and DI usage |
| P-04 | Dev-only endpoint | `CatalogSyncController.Request` is a "temporary development-only trigger" reachable by any signed-in customer while containers run in Development. Outbox-based, so it stays within RabbitMQ rules, but customers can trigger full catalogue syncs. | Phase 3 authorization test |
| P-05 | Consumer ordering | Client `RentalNotificationService.PersistAsync` runs after the processor's transaction; a failure there requeues an already-processed message. Inbox dedupe should absorb this. | Code review and duplicate-delivery test |
| P-06 | Admin DLQ policy | `InvalidOperationException` and unknown exceptions dead-letter immediately, with no retry. Transient non-SQL failures could land in the DLQ on first attempt. | Phase 3 reliability tests |
| P-07 | Publisher/consumer tests (bonus) | There are inbox, policy and contract tests, but no direct tests of `OutboxPublisher` or the consumer ack/nack paths. | Phase 5 coverage review |
| P-08 | Report date default | `ReportsController.Index` uses UTC "today"; the app elsewhere uses Lebanon time (`LebanonTime`). Possible off-by-one-day boundary in reports. | Phase 3 report checks |
| P-09 | Browser automation | Playwright is not installed. Adding it requires downloading npm packages and browser binaries. | Needs approval (see below) |

## 7. Things that look right so far

Manual ack in both consumers; ack only after the SQL transaction commits; publisher confirms with `mandatory: true`; outbox exponential backoff capped at 300 s with logging of published/failed messages; DLX/DLQ declared on both inboxes; routing-key/message-type cross-check in the Admin consumer; Admin role checks on every mutation (Staff/Manager blocked from catalogue writes and staff management); antiforgery on every POST; per-app cookie, antiforgery and Data Protection names; security stamps rechecked on every request; SignalR served from local assets; secrets supplied through `.env`/user secrets only.

## 8. Proposed next steps

1. Phase 2: write `REQUIREMENTS_MATRIX.md` against the 13 features, 4 bonuses and submission items.
2. Fix the confirmed gaps in this order: C-05 (Client poison-message handling) → C-01 (Customer role) → C-02 (health checks) → C-04 (deactivation consistency) → C-03 (charts) → C-06/C-08, each with tests.
3. Phase 3 browser testing through the built-in browser pane, with dedicated `audit-*` test accounts and data.
