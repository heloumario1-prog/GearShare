# GearShare — Requirement Traceability Matrix

Source: `Project Advanced-Prog CCE Proposal 2026-2027.pdf`, Option 1 (Online Service & Back-Office System).
Branch: `feature/final-audit-ui`. Last updated: 2026-12-01 (final).

Status key: **Done** = implemented and evidenced; **Done (fixed)** = gap closed on this branch; **Partial** = works but something the PDF names is missing; **Pending** = not yet verified at runtime.
Testing key: **Auto** = automated test; **HTTP** = WebApplicationFactory test; **Manual** = earlier manual batches 1–4 (reported by the team, not re-executed here); **Browser** = Phase 3 browser run (pending unless stated).

## Required architecture

| ID | Requirement | Implementation | Status | Testing / evidence | Gaps / action |
| --- | --- | --- | --- | --- | --- |
| A-1 | Client app: ASP.NET Core MVC + .NET backend + own DB | `GearShare.Client` (MVC, Identity), DB `GearShareClient` | Done | compose.yaml line 91; Manual batch 1 | — |
| A-2 | Admin app: MVC + backend + own DB storing data received via messages | `GearShare.Admin`, DB `GearShareAdmin`, `AdminInboxProcessor` | Done | compose.yaml line 134; Admin SQL tests | — |
| A-3 | No shared DB, no direct calls; all exchange via RabbitMQ | Separate connection strings; no `HttpClient` to the other app (only Gemini) | Done | grep: Client's only `AddHttpClient` is Gemini | Re-verify in SECURITY_REVIEW |
| A-4 | RabbitMQ with ≥1 exchange, named queues, routing keys | `gearshare.events` (topic), `gearshare.admin.inbox`, `gearshare.client.inbox`, 17 routing keys, DLX | Done | `Contracts/Messaging/RabbitMqTopology.cs`, `RoutingKeys.cs` | — |
| A-5 | Shared contracts library referenced by both apps | `GearShare.Contracts` | Done | Contracts.Tests (28) | — |
| A-6 | Two-way communication | 6 Client→Admin, 11 Admin→Client message types | Done | Contracts README; Manual batch 4 | Browser round trip in Phase 3 |
| A-7 | Messages wait in queue when Admin is offline | Durable queues, outbox on both sides | Done | E2E-REL-01/02/03 (Admin down, Client down, broker down) | — |

## Option 1 features

| # | Feature | Implementation files | Status | Testing / evidence | Gaps / action |
| --- | --- | --- | --- | --- | --- |
| 1 | Authentication & Authorization: Customer role on Client; Admin/Staff/Manager on Admin | Admin: `IdentitySeeder`, `[Authorize(Roles=…)]` on all controllers, register disabled. Client: `Data/CustomerIdentity.cs`, `Program.cs` | **Done (fixed)** | Admin HTTP tests (anonymous 401, Staff 403 on admin endpoints); `CustomerAuthorizationTests` (12) | C-01 fixed in `720415c`: Client had no Customer role. Verified in the browser (E2E-AUTH-02, E2E-SEC-01) |
| 2 | CRUD for main entities in both apps | Admin: Equipment, Categories, Maintenance, Staff, Reservations. Client: basket items (add/update/remove), inquiries, cancellations, notifications | Done | Admin SQL/HTTP tests; Manual batch 3 | Equipment "delete" is logical deactivation (C-04 inconsistency, see below) |
| 3 | EF Core + SQL Server, separate DB per app | `Data/ApplicationDbContext.cs` + `Data/Migrations` in both apps | Done | `ModelTests` (snapshot matches model); migrations applied by Admin fixture | — |
| 4 | MVC + service and repository layers in each backend | Admin: `Services/*`, `Repositories/ReportingRepository`, `DashboardRepository`. Client: `Services/*`, `Repositories/EquipmentCatalogRepository` | Done | Code inspection | Repositories cover reporting/dashboard/catalogue only; many controllers use `DbContext` directly. Acceptable, but expect examiner questions |
| 5 | RabbitMQ publish/consume with exchanges, queues, routing keys | `OutboxPublisher` (both), `AdminInboxConsumer`, `CatalogInboxConsumer`, `RabbitMqTopologySetup` | Done | Manual batch 4 | Phase 3 queue inspection |
| 6 | Shared contracts, ≥4 types both directions | `Contracts/Events/*.cs` (17 types) | Done | `MessagingJsonTests`, contract rule tests | — |
| 7 | Reliable messaging: manual ack, retry, DLQ, duplicate-safe consumers | `autoAck:false`; ack after commit; DLX + 2 DLQs; inbox tables dedupe by MessageId; `InboxFailurePolicy` (Admin); `ClientInboxRetryPolicy` (Client) | **Done (fixed)** | `InboxFailurePolicyTests`, `ClientInboxRetryPolicyTests` (10), inbox race tests | C-05 fixed in `3518560`: Client retried poison messages forever and blocked its queue. Live DLQ test pending |
| 8 | Consumers as BackgroundService in each backend | `AdminInboxConsumer`, `CatalogInboxConsumer`, `OutboxPublisher`, `BookingExpirationService`, `RabbitMqConnectionManager` | Done | `Program.cs` `AddHostedService` | — |
| 9 | SignalR: new orders on admin dashboard, status to customer without refresh | `StaffNotificationHub` + `notifications.js` (Admin), `RentalNotificationHub` + `notifications.js`/`inquiry-live.js` (Client); local `signalr.min.js` | **Done (verified + extended)** | E2E-LIFE-01, E2E-NOTIF-01..06, E2E-AUTH-02 (real WebSockets); `DashboardHttpTests` | New orders now also appear live on the Admin dashboard (Rental activity panel, `2eb2761`) |
| 10 | Reporting & dashboard: charts, statistics, summary tables, PDF/Excel export | `ReportsController`, `ReportingService`, `ReportingRepository`, `Views/Reports/Index.cshtml`, `wwwroot/js/reports.js`, dashboard `Home/Index` | **Done (fixed)** | `ReportsHttpTests` (10): roles, empty state, invalid ranges, XLSX integrity | C-03 fixed in `6956da6`: charts were `<progress>` bars; now Chart.js. Figures vs known transactions pending (Phase 3) |
| 11 | Server- and client-side validation; logging of published, consumed, failed messages | Data annotations + `_ValidationScriptsPartial`; controller checks; outbox/consumer `ILogger` calls | Partial | Admin HTTP validation tests | Consumed-message success is logged only partially (failures and publishes are logged). Verify and add an info log per consumed message if missing |
| 12 | External AI API | `GeminiRecommendationService`, `AiRecommendationsController` | Done | E2E-AI-01 (3 live recommendations); failure paths reviewed in code | Live rate-limit test not executed |
| 13 | Payment gateway (dummy); result sent to Admin as a message | `DummyPaymentsController` → outbox `PaymentResultRecorded` → `BookingPaymentService` | Done | `BookingPaymentTests`; Manual batch 4 | — |

## Bonus features

| Bonus | Implementation | Status | Evidence | Action |
| --- | --- | --- | --- | --- |
| Docker Compose for apps, DBs, RabbitMQ | `compose.yaml`, two Dockerfiles, `.env.example` | Done | 4 containers running | — |
| Outbox pattern | `OutboxMessage` tables + `OutboxPublisher` in both apps; publisher confirms; backoff | Done | `OutboxRetryPolicyTests`, `CatalogueSyncTransactionTests` | Phase 3 outage test |
| Health checks + RabbitMQ Management UI | `Services/HealthChecks.cs` (both apps), `/health`, compose healthchecks; Management UI on 15673 | **Done (fixed)** | `Health_endpoint_is_anonymous_and_reports_status_only`; C-02 fixed in `2baef93` | Live container health pending |
| Unit tests for publishers and consumers | Inbox processors, failure/retry policies, contracts | Partial | 238 xUnit + 22 browser tests | Retry/dead-letter decisions are unit-tested; `OutboxPublisher` and the consumer ack/nack loop are covered by browser outage tests, not by unit tests |

## Submission requirements

| Item | Status | Action |
| --- | --- | --- |
| Complete VS solution (both apps + contracts) | Done (`GearShare.slnx`) | — |
| EF migrations for both DBs | Done | — |
| RabbitMQ setup / docker-compose | Done (`docs/DOCKER_SETUP.md`) | — |
| Documentation: features, architecture diagram, message catalogue (direction, exchange, queue), screenshots | Done | `docs/ARCHITECTURE.md` (`39da7c6`), `audit/screenshots/` |
| 3–5 min demo incl. offline app | Done | `docs/DEMO_SCRIPT.md`, `docs/ARCHITECTURE.md` (scenario) |

## Other confirmed items under tracking

| ID | Item | Status |
| --- | --- | --- |
| C-04 | Deactivation refused for equipment with history | Fixed (`04957a8`, option A) |
| C-06 | Opt-in SQL race test reports Passed when not run | Open |
| C-08 | Leftover LocalDB connection string in Admin appsettings | Open |
