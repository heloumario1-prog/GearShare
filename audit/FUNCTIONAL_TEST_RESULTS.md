# GearShare — Functional Test Results (Phase 3)

Date: 2026-12-01 (Lebanon evening, UTC+2). Branch: `feature/final-audit-ui`.
Environment: Docker Compose stack on the developer machine (Client :5080, Admin :5081, RabbitMQ :5673/:15673, SQL Server :14333), images rebuilt from this branch.
Browser automation: Playwright 1.49.1, headless Chromium 131 (`e2e/`). Every result below was produced by an actual run; nothing is inferred.

How to reproduce: see "Running the browser tests" at the end.

Test data: every record created by these tests is labelled. Accounts use `audit-<tag>-<timestamp>@gearshare.test`; equipment uses SKU `AUDIT-<timestamp>` and names starting with "Audit E2E"; customer names start with "Audit".

## Summary

| Area | Tests | Pass | Fail | Blocked / not executed |
| --- | ---: | ---: | ---: | ---: |
| Infrastructure and authentication | 6 | 6 | 0 | 0 |
| Rental and payment lifecycle | 1 | 1 | 0 | 0 |
| SignalR and notifications | 1 (6 checks) | 1 | 0 | 0 |
| Cancellation and withdrawal | 4 | 4 | 0 | 0 |
| RabbitMQ reliability | 3 | 3 | 0 | 0 |
| Validation, security, Gemini | 7 | 7 | 0 | 0 |
| **Browser total** | **22** | **22** | **0** | **0** |
| Report figures vs known transactions (SQL-backed xUnit) | 2 | 2 | 0 | 0 |
| Reports HTTP (roles, empty state, ranges, XLSX, /health) | 11 | 11 | 0 | 0 |

Failures seen while writing the tests were test-script problems (wrong selector, reading the unread badge before its first fetch, the Client showing one stage panel at a time, reservations only reaching Admin after offer acceptance). Each was fixed in the test and re-run; none was an application defect. They are not counted above.

## Results

| ID | Scenario | Expected | Actual | Result | Evidence | Related fix |
| --- | --- | --- | --- | --- | --- | --- |
| E2E-INF-client | `GET :5080/health` anonymously | 200 `Healthy` | 200 `Healthy` | Pass | smoke.spec.js | C-02 (`2baef93`) |
| E2E-INF-admin | `GET :5081/health` anonymously | 200 `Healthy` | 200 `Healthy` | Pass | smoke.spec.js | C-02 |
| E2E-INF-assets | SignalR (both apps) and Chart.js served from the app, no CDN | 200 for each local file | 200 | Pass | smoke.spec.js | C-03 (`6956da6`) |
| E2E-AUTH-01 | Anonymous user opens basket, notifications, AI guide | Redirect to login | Redirected | Pass | smoke.spec.js | — |
| E2E-AUTH-02 | Register, confirm, sign in, open customer pages | 200 on customer pages; WebSocket to `/hubs/rentals` | 200; WebSocket opened | Pass | smoke.spec.js | C-01 (`720415c`) — new accounts get the Customer role |
| E2E-AUTH-03 | Customer signed in on Client opens Admin | Admin asks for login; only `GearShare.Client.Auth` cookie | As expected | Pass | smoke.spec.js | — |
| E2E-LIFE-01 | Admin creates equipment → catalogue sync → inquiry (2 units × 40 USD × 1 day) → automatic offer → accept → Admin approve → pay → pickup → return | Offer total 80.00; offer, payment step and Returned status appear on the Client **without reload**; booking appears in the open Admin list **without reload**; WebSockets on both hubs | All as expected, 52 s | Pass | lifecycle.spec.js; `screenshots/e2e-client-offer.png`, `e2e-admin-reservations-live.png`, `e2e-client-paid.png`, `e2e-admin-rental-returned.png`, `e2e-client-returned.png` | — |
| E2E-NOTIF-01 | Customer inquiry while Admin and a second staff member watch the Reservations list | Both staff unread counters rise live | Rose live | Pass | notifications.spec.js | — |
| E2E-NOTIF-02 | Automatic offer reaches the customer | Customer counter rises live | Rose live | Pass | notifications.spec.js | — |
| E2E-NOTIF-03 | Second customer's inbox | Counter 0; none of customer A's items | As expected | Pass | notifications.spec.js | — |
| E2E-NOTIF-04 | Persistent history and "Mark all as read" (customer) | Items stay listed after reload; counter 0 | As expected | Pass | notifications.spec.js | — |
| E2E-NOTIF-05 | Admin marks all read | Admin 0; the other staff member still has unread items | As expected | Pass | notifications.spec.js; `screenshots/e2e-staff-unread-after-admin-read.png` | — |
| E2E-NOTIF-06 | Customer B posts customer A's notification id to `/Notifications/Open` | 404 | 404 | Pass | notifications.spec.js | — |
| E2E-CANC-01 | Customer declines an offer | Client shows Declined; no Admin reservation | As expected | Pass | cancellation.spec.js | — |
| E2E-CANC-02 | Accept, then withdraw before approval | Client shows Withdrawn; any Admin row is Cancelled | As expected | Pass | cancellation.spec.js; `screenshots/e2e-client-withdrawn.png` | — |
| E2E-CANC-03 | Approved booking, customer requests cancellation, Admin approves | Request button disappears after one request; Admin and Client show Cancelled | As expected | Pass | cancellation.spec.js; `screenshots/e2e-client-cancelled.png` | — |
| E2E-CANC-04 | Same, Admin rejects with a reason | Customer sees the reason; booking not cancelled | As expected | Pass | cancellation.spec.js | — |
| E2E-REL-01 | Stop Admin; customer submits an inquiry; start Admin | Message waits in `gearshare.admin.inbox` (depth > 0); offer reaches the customer after restart; queue drains to 0 | As expected | Pass | reliability.spec.js; `screenshots/e2e-rel-admin-offline-client.png` | — |
| E2E-REL-02 | Stop Client; Admin renames equipment; start Client | Message waits in `gearshare.client.inbox`; rename visible in the catalogue after restart; queue drains | As expected | Pass | reliability.spec.js | — |
| E2E-REL-03 | Stop RabbitMQ; customer submits; start RabbitMQ | Client `/health` = `Degraded`; site keeps working; inquiry held in the SQL Outbox and delivered after recovery (offer appears) | As expected | Pass | reliability.spec.js; `screenshots/e2e-rel-broker-down-client.png` | C-02 |
| E2E-SEC-01 | Real Staff and Manager sign-ins | Staff: AccessDenied on Reports, Staff, equipment/category/maintenance create; 200 on Reservations, Equipment, Rentals, Notifications. Manager: 200 on Reports; AccessDenied on Staff and equipment create | As expected | Pass | security.spec.js; `screenshots/e2e-manager-reports.png` | — |
| E2E-SEC-02 | Customer B opens customer A's inquiry URL | 404 | 404 | Pass | security.spec.js | — |
| E2E-SEC-03 | POST without antiforgery token (Client basket, Admin mark-all) | 400 | 400 | Pass | security.spec.js | — |
| E2E-SEC-04 | Customer name `<img src=x onerror=…>` shown in the Admin list | Shown as text; no script runs | As expected | Pass | security.spec.js | — |
| E2E-SEC-05 | Client checks bypassed: duplicate SKU, negative price, negative stock; inquiry end before start | Server rejects with field errors | As expected (≥3 errors incl. SKU; inquiry not created) | Pass | security.spec.js; `screenshots/e2e-admin-validation.png` | — |
| E2E-SEC-06 | Malformed and unknown ids on both apps | ≥400; no stack trace in the page | As expected | Pass | security.spec.js | — |
| E2E-AI-01 | Ask the AI Gear Guide for an interview camera | Recommendations from the catalogue, or a friendly message; catalogue still works | 3 live Gemini recommendations, all real catalogue items | Pass | security.spec.js; `screenshots/e2e-ai-recommendations.png` | — |
| RPT-01 | Report for March 2026 against hand-built transactions | Accepted 150.50 USD (excludes failed, reconciliation, EUR, 1 April); 1 reconciliation; month row 2026-03 = 150.50; 2 Approved + 1 Cancelled; Camera 3, Tripod 2 units | Exact match | Pass | `ReportingServiceTests` | — |
| RPT-02 | Empty period | Zeroes, no rows | As expected | Pass | `ReportingServiceTests` | — |
| RPT-03..13 | Reports roles, empty state, invalid ranges, XLSX integrity, /health | See `ReportsHttpTests` | All pass | Pass | `ReportsHttpTests` | C-03, C-02 |

## Not executed, and why

| Scenario | Status | Reason |
| --- | --- | --- |
| Live dead-letter routing by injecting a malformed message | Not executed | The brief forbids injecting malformed messages into queues that hold real data, and there is no isolated broker. Dead-letter decisions are covered by `InboxFailurePolicyTests` (Admin) and `ClientInboxRetryPolicyTests` (Client), and both inbox queues are declared with `x-dead-letter-exchange`. |
| Gemini unavailable / rate-limited, live | Not executed live | Would need revoking the key or exhausting the quota. The code maps 429, 401/403, 404, timeouts, network and JSON errors to friendly messages (`GeminiRecommendationService.cs` lines 182–330); the catalogue works without Gemini. |
| SignalR reconnection after an app restart | Partially covered | E2E-REL-01/02 restart each app while customer pages stay open, and the live offer still arrives after the restart. A dedicated "network cut" test was not run. |
| Long-running payment expiry (30 min) and cancellation deadline boundaries | Not executed in the browser | Time-based; covered by `CancellationWindowAndWithdrawalContractTests`, `RentalCancellationPolicyTests` and the Admin `BookingExpirationService` tests. |

## Observations to address later (not failures)

| ID | Observation |
| --- | --- |
| O-01 | The Client shows raw status codes such as `BookingPaid` and `BookingConfirmed` in the status chip. To fix in Phase 4. |
| O-02 | Admin notification "View reservations" always opens the Reservations list, not the related reservation, because staff notifications store only a title. |
| O-03 | The Client inquiry page shows one stage panel at a time. After approval the page stays on the Payment panel, so the cancellation form is one click away on another stage. |
| O-04 | Audit test equipment is active in the shared catalogue and can appear in AI recommendations. Cleanup is planned before submission (deactivate `AUDIT-*` items, disable `audit-*` staff accounts). |

## Running the browser tests

```powershell
docker compose up -d
cd e2e
npm install
npx playwright install chromium
$env:GEARSHARE_E2E_ADMIN_EMAIL = "<seed admin email>"
$env:GEARSHARE_E2E_ADMIN_PASSWORD = "<seed admin password>"
$env:GEARSHARE_E2E_RABBITMQ_USER = "<rabbitmq user>"
$env:GEARSHARE_E2E_RABBITMQ_PASSWORD = "<rabbitmq password>"
npm test
```

Without the Admin variables only the smoke tests run; the others are skipped, not failed. `reliability.spec.js` stops and restarts containers; run it only on a local stack. The pickup step needs the rental to start today in Lebanon time, so run the lifecycle test at least 30 minutes before midnight (UTC+2).
