# Admin regression review — 14 November 2026

Final result: **91 passed, 0 failed, 0 skipped**. The solution builds with **0 warnings and 0 errors**.
Branch: `feature/mario-admin`. No branch switch, commit, push or merge was performed.
No `AGENTS.md` was found in the repository (including hidden directories, excluding Git/build artifacts) or its parent directories.

## Changes made in this batch

The working tree already contained the Admin reservation implementation and related maintenance/stock changes when this review began. Those changes were preserved; the list below describes this review's additions and edits, not all existing working-tree changes.

| File | Purpose |
| --- | --- |
| `GearShare.Admin/Services/SqlServerErrors.cs` | Recognize SQL deadlock 1205 through EF Core exception wrappers. |
| `GearShare.Admin/Controllers/ReservationsController.cs` | Return the existing retry message for wrapped deadlocks during decisions. |
| `GearShare.Admin/Controllers/MaintenanceController.cs` | Return the existing retry validation message for wrapped scheduling deadlocks. |
| `GearShare.Admin/Controllers/EquipmentsController.cs` | Return the existing retry validation message for wrapped stock-edit deadlocks. |
| `GearShare.Admin.Tests/GearShare.Admin.Tests.csproj` | Dedicated .NET 10 xUnit, SQL Server and MVC HTTP integration test project. |
| `GearShare.Admin.Tests/SqlFixture.cs` | Generate disposable SQL database names, apply existing migrations, enforce test host isolation, provide test identities, and guard database deletion. |
| `GearShare.Admin.Tests/StockTests.cs` | 47 SQL-backed cases for availability, decisions, snapshots, history, constraints and races. |
| `GearShare.Admin.Tests/HttpTests.cs` | 43 HTTP cases for authorization, antiforgery, rendered reservation pages and form validation. |
| `GearShare.Admin.Tests/ModelTests.cs` | Verify that the existing migration snapshot matches the application model. |
| `GearShare.Admin.Tests/README.md` | Reproduction instructions, findings, results and limitations. |

No source changes were made to Client or Contracts. The solution file was left unchanged to keep edits within the requested scope; run the dedicated test project explicitly.

## Confirmed application bug fixed

Real concurrent SQL operations produced `InvalidOperationException -> DbUpdateException -> SqlException (1205)` from EF Core's SQL Server execution strategy. The original controllers handled direct SQL exceptions and update exceptions, but this outer wrapper escaped and caused an unhandled request failure.

The exception filters now recognize only deadlock 1205 anywhere in the inner-exception chain. They retain the existing error/retry behavior and serializable transactions. No authorization, validation or business rule was weakened, and no automatic retry was added. All six race scenarios passed after the change.

## Executed coverage

| Requested check | Executed evidence |
| --- | --- |
| Solution builds; reservation Razor compiles | Initial and final solution builds passed. HTTP rendered Index, Details and CreateTest from `Views/Reservations`. |
| Approval validates active equipment/category, dates, lines, prices and stock | SQL cases reject inactive equipment/category, past dates, periods over 365 days, missing lines, insufficient quantity, zero price and unsupported currency. SQL checks reject zero quantity, nonpositive periods and duplicate equipment lines. HTTP validates zero request quantity. |
| Non-approved states do not hold stock | Parameterized tests for Requested, Rejected, Cancelled and Approved. |
| Shared timeline; inclusive start/exclusive end; adjacent, separate and partial periods | SQL boundary cases and combined peak tests include approved reservations, active maintenance and cancelled maintenance. |
| Multiple lines; immutable approved prices/totals | Approval uses changed catalogue prices, stores each line and total, preserves them after further catalogue edits, and rolls back snapshots when another line fails. |
| Maintenance protection | Overlapping maintenance cannot consume approved stock; adjacent maintenance succeeds. |
| Stock reduction protection | Reject below combined ongoing/future peak; allow the exact peak despite separate later commitments. |
| History prevents deletion | Requested/rejected/cancelled reservation history and cancelled past maintenance block controller deletion and SQL foreign-key deletion. |
| Cancellation and transitions | Releases approved quantities, permits requested cancellation, blocks rejected/cancelled decisions and cancellation of approved rentals that have started. Reasons are required and limited to 1000 characters. |
| Rowversion/repeated decisions | SQL-generated versions change; stale controller decisions and EF updates fail; missing/malformed versions fail; repeated decisions preserve the committed status. |
| Concurrent stock protection | Six scenarios, each repeated three times with fresh data: approval/approval, approval/maintenance, approval/stock edit, maintenance/stock edit, maintenance/maintenance and conflicting decisions on one reservation. |
| Authorization | Anonymous protected GET/POST requests are challenged. Staff catalogue writes, maintenance scheduling/cancellation, staff management and test creation return 403, including direct POSTs with valid antiforgery tokens. Staff can render reservation review and approve via HTTP. |
| Test creation requires Admin AND Development | Staff denied GET/POST in Development; Admin receives 404 for GET/POST in Production and Staging; Development Admin creates a Requested record that holds no stock. |

Concurrency tests actually ran against local Microsoft SQL Server. Each race opened two distinct physical connections and two separate DbContexts, then used a transaction interceptor barrier to ensure both SQL transactions existed before either operation read stock. Tests assert the combined commitment peak never exceeds physical stock and that an operation actually succeeds. This is 18 races / 36 operations in the final suite, not an in-memory concurrency simulation.

## Database safety and harness findings

Connection settings were inspected without printing passwords or full connection strings. The SQL fixture derives server/authentication settings from Admin configuration and replaces the database name with `GearShare_AdminTests_<random GUID>`. Existing migrations are applied with `MigrateAsync`; no InMemory, SQLite, EnsureCreated or migration-warning suppression is used. Teardown checks the exact generated name before deleting its database. Both final-suite fixture databases were removed successfully.

An early HTTP harness run exposed an isolation mistake: `Program` captures its connection string before the WebApplicationFactory configuration override takes effect. Thus those initial HTTP requests used the configured application connection, not the disposable database. No destructive command was issued against that database; the request IDs referred to isolated test data absent there, and the creation form did not save. Application startup Identity seeding also ran; this review cannot establish whether that idempotent seeding made any changes on that initial run. This is a limitation of the initial test execution, not evidence of database isolation.

The corrected harness uses `ConfigureTestServices` to replace all EF options registrations before application startup and verifies the resolved database. All 43 final HTTP tests ran successfully against the disposable database. The initial HTTP results are not counted as verification.

Another harness correction supplied the same Identity store key-length configuration as `AddDefaultIdentity`. Standalone test contexts otherwise report false model differences (450 versus 128-character Identity keys). No application schema or migration was changed to work around this.

## Exact build/test commands and outcomes

Run from the repository root. SQL-dependent commands required sandbox elevation to access local SQL Server. Package restore required elevation for NuGet access.

```powershell
dotnet build GearShare.slnx --no-restore
dotnet restore GearShare.Admin.Tests/GearShare.Admin.Tests.csproj
dotnet test GearShare.Admin.Tests/GearShare.Admin.Tests.csproj --no-restore --logger "trx;LogFileName=admin-regression.trx"
dotnet test GearShare.Admin.Tests/GearShare.Admin.Tests.csproj --no-restore --filter FullyQualifiedName~ModelTests
dotnet test GearShare.Admin.Tests/GearShare.Admin.Tests.csproj --no-restore --logger "trx;LogFileName=admin-regression.trx" > GearShare.Admin.Tests/TestResults/latest-run.log 2>&1
dotnet test GearShare.Admin.Tests/GearShare.Admin.Tests.csproj --no-restore --filter FullyQualifiedName~HttpTests --logger "trx;LogFileName=http-regression.trx" > GearShare.Admin.Tests/TestResults/http-run.log 2>&1
dotnet test GearShare.Admin.Tests/GearShare.Admin.Tests.csproj --no-restore --logger "trx;LogFileName=admin-final.trx" > GearShare.Admin.Tests/TestResults/final-run.log 2>&1
git diff --check
```

| Execution | Passed | Failed | Skipped | Explanation |
| --- | ---: | ---: | ---: | --- |
| Initial solution build | — | — | — | Passed, 0 warnings/errors. |
| Restore, sandboxed / elevated retry | — | — | — | NU1301 socket access denied / restore succeeded. |
| First suite | 0 | 83 | 0 | Fixture Identity configuration mismatch; not business-test failures. |
| Model diagnostic | 0 | 1 | 0 | Identified the Identity key-length mismatch. |
| Full suite after Identity fix, sandboxed | 1 | 83 | 0 | Model passed; SQL socket access blocked. |
| Same command, elevated | 53 | 31 | 0 | Confirmed wrapped-deadlock bug; also exposed initial HTTP harness configuration/token errors. |
| Full suite after deadlock fix and first host correction | 41 | 43 | 0 | All SQL/model cases passed; explicit HTTP connection check exposed the remaining host registration timing issue. |
| HTTP suite after ConfigureTestServices correction | 43 | 0 | 0 | Actual isolated HTTP integration checks passed. |
| Final complete suite, including seven added validation cases and stronger race synchronization | **91** | **0** | **0** | 47 SQL-backed cases, 43 HTTP cases, 1 model case. |
| Final solution build | — | — | — | Passed, 0 warnings/errors. |
| Whitespace check | — | — | — | `git diff --check` passed. |

The repeated full-suite executions used the same exact command shown above with `latest-run.log`; the log and `admin-regression.trx` were overwritten between diagnostic runs. Final artifacts are `TestResults/admin-final.trx` and `TestResults/final-run.log`; HTTP evidence is `TestResults/http-regression.trx`. Build outputs and test results are Git-ignored.

For another SQL instance, optionally set `GEARSHARE_TEST_SQL` to a connection string privately in your shell. Its database name is always replaced with a fresh test name. The account must be able to create/drop its disposable database. SQL unavailability fails the tests rather than silently skipping them.

## Remaining limits and commit readiness

No browser automation tool was available. HTTP tests verify server-rendered HTML, MVC binding, routing, antiforgery and authorization, but not visual layout, JavaScript validation, responsive behavior or real Identity sign-in/security-stamp behavior. Test authentication supplies role-bearing principals only inside the test host; production authentication was unchanged.

No confirmed application failure remains in the executed scope. The reviewed code and regression project are ready for commit review, with the browser limits and initial HTTP harness database-isolation incident disclosed above. Existing uncommitted changes still need the owner's normal review. Nothing was committed or pushed.
