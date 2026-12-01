using System.Security.Claims;
using System.Data.Common;
using System.Collections.Concurrent;
using GearShare.Admin.Controllers;
using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Admin.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using GearShare.Admin.Services.Messaging;

namespace GearShare.Admin.Tests;

public sealed class StockTests(SqlFixture sql) : IClassFixture<SqlFixture>
{
    private static DateOnly Day => DateOnly.FromDateTime(DateTime.Today).AddDays(10);

    private async Task<Equipment> Equipment(int stock = 10)
    {
        await using var db = sql.Context();
        var category = new EquipmentCategory { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString("N") };
        var e = new Equipment { Id = Guid.NewGuid(), SKU = Guid.NewGuid().ToString("N"), Name = "Camera",
            Category = category, TotalQuantity = stock, DailyPrice = 12.50m };
        db.Add(e); await db.SaveChangesAsync(); return e;
    }

    private async Task<Reservation> Request(Equipment e, int quantity = 1, int start = 0, int end = 3,
        ReservationStatus status = ReservationStatus.Requested, Equipment? second = null)
    {
        await using var db = sql.Context();
        var r = new Reservation { Id = Guid.NewGuid(), CustomerId = "test", CustomerName = "Test customer",
            CustomerEmail = "test@example.test", StartDate = Day.AddDays(start), EndDate = Day.AddDays(end),
            Status = status, CreatedAtUtc = DateTimeOffset.UtcNow,
            ApprovedTotal = status == ReservationStatus.Approved ? 1 : null,
            ReviewedAtUtc = status == ReservationStatus.Approved ? DateTimeOffset.UtcNow : null };
        r.Items.Add(Line(e, quantity));
        if (second != null) r.Items.Add(Line(second, quantity));
        db.Add(r); await db.SaveChangesAsync(); return r;
    }

    private static ReservationItem Line(Equipment e, int quantity) => new()
    { Id = Guid.NewGuid(), EquipmentId = e.Id, EquipmentName = e.Name, EquipmentSKU = e.SKU, Quantity = quantity };

    private async Task Maintenance(Equipment e, int quantity, int start, int end, bool cancelled = false)
    {
        await using var db = sql.Context();
        db.Add(new EquipmentMaintenance { Id = Guid.NewGuid(), EquipmentId = e.Id, Quantity = quantity,
            StartDate = Day.AddDays(start), EndDate = Day.AddDays(end), Reason = "Repair", IsCancelled = cancelled });
        await db.SaveChangesAsync();
    }

    private static T Prepare<T>(T controller) where T : Controller
    {
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[] {
            new Claim(ClaimTypes.NameIdentifier, "reviewer"), new Claim(ClaimTypes.Role, "Admin") }, "Test"));
        controller.TempData = new TempDataDictionary(controller.HttpContext, new MemoryTempData());
        return controller;
    }
    private static ReservationsController Reservations(ApplicationDbContext db)
        => Prepare(new ReservationsController(
            db,
            new(db),
            new TestEnvironment(),
            NullLogger<ReservationsController>.Instance,
            new CatalogueEventService(db)));
    private static MaintenanceController Maintenances(ApplicationDbContext db) => Prepare(new MaintenanceController(
        db, new(db), NullLogger<MaintenanceController>.Instance));
    private static EquipmentsController Equipments(ApplicationDbContext db) => Prepare(new EquipmentsController(
        db, new(db), NullLogger<EquipmentsController>.Instance,
        new CatalogueEventService(db)));
    private async Task<Reservation> Reload(Guid id)
    {
        await using var db = sql.Context(); return await db.Reservations.Include(r => r.Items).SingleAsync(r => r.Id == id);
    }
    private static string Version(Reservation r) => Convert.ToBase64String(r.RowVersion);

    [Theory]
    [InlineData(ReservationStatus.Requested, 10)]
    [InlineData(ReservationStatus.Rejected, 10)]
    [InlineData(ReservationStatus.Cancelled, 10)]
    [InlineData(ReservationStatus.Approved, 6)]
    public async Task Only_approved_reservations_hold_stock(ReservationStatus status, int expected)
    {
        var e = await Equipment(); await Request(e, 4, status: status);
        await using var db = sql.Context();
        Assert.Equal(expected, (await new EquipmentAvailabilityService(db).GetAsync(e.Id, Day, Day.AddDays(3))).AvailableQuantity);
    }

    [Theory]
    [InlineData(-2, 0, 0)] // end exclusive
    [InlineData(3, 5, 0)] // adjacent start
    [InlineData(0, 1, 4)] // start inclusive
    [InlineData(-1, 1, 4)] // partial overlap
    [InlineData(2, 5, 4)]
    public async Task Timeline_boundaries(int start, int end, int expectedPeak)
    {
        var e = await Equipment(); await Request(e, 4, start, end, ReservationStatus.Approved);
        await using var db = sql.Context();
        Assert.Equal(expectedPeak, (await new EquipmentAvailabilityService(db).GetAsync(e.Id, Day, Day.AddDays(3))).PeakUnavailableQuantity);
    }

    [Fact]
    public async Task Combined_timeline_uses_peak_not_sum_and_ignores_cancelled_maintenance()
    {
        var e = await Equipment();
        await Request(e, 4, 0, 2, ReservationStatus.Approved);
        await Request(e, 5, 4, 6, ReservationStatus.Approved);
        await Maintenance(e, 3, 1, 3); await Maintenance(e, 10, 0, 6, true);
        await using var db = sql.Context();
        var result = await new EquipmentAvailabilityService(db).GetAsync(e.Id, Day, Day.AddDays(6));
        Assert.Equal(7, result.PeakUnavailableQuantity); Assert.Equal(3, result.AvailableQuantity);
    }

    [Fact]
    public async Task Approval_freezes_current_prices_and_totals_for_multiple_lines()
    {
        var e = await Equipment(); var second = await Equipment(); var r = await Request(e, 2, second: second);
        await using (var db = sql.Context())
        {
            await db.Equipment.Where(x => x.Id == e.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.DailyPrice, 20m));
            var c = Reservations(db); await c.Approve(r.Id, Version(r)); Assert.True(c.TempData.ContainsKey("Success"));
        }
        var approved = await Reload(r.Id);
        Assert.Equal(ReservationStatus.Approved, approved.Status); Assert.Equal(195m, approved.ApprovedTotal);
        Assert.Equal(20m, approved.Items.Single(x => x.EquipmentId == e.Id).ApprovedDailyPrice);
        await using (var db = sql.Context())
            await db.Equipment.Where(x => x.Id == e.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.DailyPrice, 99m));
        Assert.Equal(195m, (await Reload(r.Id)).ApprovedTotal);
        Assert.Equal(20m, (await Reload(r.Id)).Items.Single(x => x.EquipmentId == e.Id).ApprovedDailyPrice);
    }

    [Theory]
    [InlineData("inactive-equipment")]
    [InlineData("inactive-category")]
    [InlineData("past")]
    [InlineData("too-long")]
    [InlineData("no-lines")]
    [InlineData("insufficient")]
    [InlineData("zero-price")]
    [InlineData("currency")]
    public async Task Invalid_approval_does_not_change_status_or_snapshot(string scenario)
    {
        var e = await Equipment();
        var r = await Request(e, scenario == "insufficient" ? 11 : 1,
            scenario == "past" ? -20 : 0, scenario == "past" ? -19 : scenario == "too-long" ? 366 : 3);
        await using (var db = sql.Context())
        {
            var equipment = await db.Equipment.Include(x => x.Category).SingleAsync(x => x.Id == e.Id);
            switch (scenario)
            {
                case "inactive-equipment": equipment.IsActive = false; break;
                case "inactive-category": equipment.Category!.IsActive = false; break;
                case "zero-price": equipment.DailyPrice = 0; break;
                case "currency": equipment.Currency = "EUR"; break;
                case "no-lines": db.ReservationItems.RemoveRange(await db.ReservationItems.Where(x => x.ReservationId == r.Id).ToListAsync()); break;
            }
            await db.SaveChangesAsync();
        }
        await using (var db = sql.Context())
        {
            var c = Reservations(db); await c.Approve(r.Id, Version(r)); Assert.True(c.TempData.ContainsKey("Error"));
        }
        var actual = await Reload(r.Id); Assert.Equal(ReservationStatus.Requested, actual.Status);
        Assert.Null(actual.ApprovedTotal); Assert.All(actual.Items, item => Assert.Null(item.ApprovedDailyPrice));
    }

    [Fact]
    public async Task Failure_on_second_line_rolls_back_all_snapshots()
    {
        var e = await Equipment(); var second = await Equipment(0); var r = await Request(e, second: second);
        await using (var db = sql.Context()) await Reservations(db).Approve(r.Id, Version(r));
        var actual = await Reload(r.Id); Assert.Equal(ReservationStatus.Requested, actual.Status);
        Assert.All(actual.Items, item => Assert.Null(item.ApprovedDailyPrice));
    }

    [Fact]
    public async Task Maintenance_cannot_take_approved_stock_but_adjacent_period_is_allowed()
    {
        var e = await Equipment(5); await Request(e, 4, status: ReservationStatus.Approved);
        await using (var db = sql.Context())
        {
            var c = Maintenances(db);
            Assert.IsType<ViewResult>(await c.Create(new EquipmentMaintenance { EquipmentId = e.Id, Quantity = 2,
                StartDate = Day, EndDate = Day.AddDays(1), Reason = "Repair" }));
            Assert.False(c.ModelState.IsValid);
        }
        await using (var db = sql.Context())
        {
            var c = Maintenances(db);
            Assert.IsType<RedirectToActionResult>(await c.Create(new EquipmentMaintenance { EquipmentId = e.Id, Quantity = 5,
                StartDate = Day.AddDays(3), EndDate = Day.AddDays(4), Reason = "Repair" }));
        }
        await using var check = sql.Context(); Assert.Equal(1, await check.EquipmentMaintenances.CountAsync(x => x.EquipmentId == e.Id));
    }

    [Theory]
    [InlineData(6, false)]
    [InlineData(7, true)]
    public async Task Stock_reduction_respects_peak_combined_ongoing_and_future_commitments(int stock, bool allowed)
    {
        var e = await Equipment();
        await Request(e, 4, -12, 2, ReservationStatus.Approved); // already ongoing today
        await Maintenance(e, 3, -11, 3);
        await Request(e, 5, 4, 6, ReservationStatus.Approved);
        e.TotalQuantity = stock;
        await using (var db = sql.Context())
        {
            var c = Equipments(db); await c.Edit(e.Id, e); Assert.Equal(allowed, c.ModelState.IsValid);
        }
        await using var check = sql.Context();
        Assert.Equal(allowed ? stock : 10, (await check.Equipment.FindAsync(e.Id))!.TotalQuantity);
    }

    [Theory]
    [InlineData("requested")]
    [InlineData("rejected")]
    [InlineData("cancelled")]
    [InlineData("maintenance")]
    public async Task History_is_kept_when_deactivating_and_blocks_database_deletion(string history)
    {
        var e = await Equipment();
        if (history == "maintenance") await Maintenance(e, 1, -20, -19, true);
        else await Request(e, status: Enum.Parse<ReservationStatus>(history, true));
        // Deactivation is logical: it succeeds and keeps the row and its history.
        await using (var db = sql.Context())
        {
            var c = Equipments(db); Assert.IsType<RedirectToActionResult>(await c.DeleteConfirmed(e.Id));
        }
        await using (var after = sql.Context())
        {
            var kept = await after.Equipment.FindAsync(e.Id);
            Assert.NotNull(kept); Assert.False(kept!.IsActive);
            Assert.True(await after.ReservationItems.AnyAsync(i => i.EquipmentId == e.Id)
                || await after.EquipmentMaintenances.AnyAsync(m => m.EquipmentId == e.Id));
        }
        // Physical deletion is still impossible at the database level.
        await using var check = sql.Context(); check.Remove((await check.Equipment.FindAsync(e.Id))!);
        await Assert.ThrowsAsync<DbUpdateException>(() => check.SaveChangesAsync());
    }

    [Fact]
    public async Task Cancellation_releases_stock_and_stale_or_repeated_decisions_cannot_overwrite()
    {
        var e = await Equipment(); var r = await Request(e, 4);
        await using (var db = sql.Context()) await Reservations(db).Approve(r.Id, Version(r));
        var approved = await Reload(r.Id); Assert.False(r.RowVersion.SequenceEqual(approved.RowVersion));
        await using (var db = sql.Context()) await Reservations(db).Reject(r.Id, Version(r), "Stale decision");
        Assert.Equal(ReservationStatus.Approved, (await Reload(r.Id)).Status);
        await using (var db = sql.Context()) await Reservations(db).Reject(r.Id, Version(approved), "Already approved");
        Assert.Equal(ReservationStatus.Approved, (await Reload(r.Id)).Status);
        await using (var db = sql.Context()) await Reservations(db).Cancel(r.Id, Version(approved), "Customer request");
        var cancelled = await Reload(r.Id); Assert.Equal(ReservationStatus.Cancelled, cancelled.Status);
        await using (var db = sql.Context()) await Reservations(db).Approve(r.Id, Version(cancelled));
        Assert.Equal(ReservationStatus.Cancelled, (await Reload(r.Id)).Status);
        await using var check = sql.Context();
        Assert.Equal(10, (await new EquipmentAvailabilityService(check).GetAsync(e.Id, Day, Day.AddDays(3))).AvailableQuantity);
    }

    [Theory]
    [InlineData(ReservationStatus.Requested, 0, true)]
    [InlineData(ReservationStatus.Rejected, 0, false)]
    [InlineData(ReservationStatus.Cancelled, 0, false)]
    [InlineData(ReservationStatus.Approved, -10, false)]
    [InlineData(ReservationStatus.Approved, -11, false)]
    public async Task Cancellation_preserves_allowed_transitions(ReservationStatus status, int start, bool allowed)
    {
        var e = await Equipment(); var r = await Request(e, start: start, status: status);
        await using (var db = sql.Context()) await Reservations(db).Cancel(r.Id, Version(r), "Customer request");
        Assert.Equal(allowed ? ReservationStatus.Cancelled : status, (await Reload(r.Id)).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-base64")]
    public async Task Missing_or_malformed_versions_are_rejected(string? version)
    {
        var e = await Equipment(); var r = await Request(e);
        await using var db = sql.Context();
        Assert.IsType<BadRequestObjectResult>(await Reservations(db).Approve(r.Id, version));
        Assert.Equal(ReservationStatus.Requested, (await Reload(r.Id)).Status);
    }

    [Theory]
    [InlineData("reject", "")]
    [InlineData("cancel", " ")]
    [InlineData("reject", "too-long")]
    [InlineData("cancel", "too-long")]
    public async Task Decisions_require_a_valid_reason(string action, string reason)
    {
        var e = await Equipment(); var r = await Request(e);
        if (reason == "too-long") reason = new string('x', 1001);
        await using var db = sql.Context(); var c = Reservations(db);
        if (action == "reject") await c.Reject(r.Id, Version(r), reason);
        else await c.Cancel(r.Id, Version(r), reason);
        Assert.True(c.TempData.ContainsKey("Error"));
        Assert.Equal(ReservationStatus.Requested, (await Reload(r.Id)).Status);
    }

    [Theory]
    [InlineData("approve-approve")]
    [InlineData("approve-maintenance")]
    [InlineData("approve-stock")]
    [InlineData("maintenance-stock")]
    [InlineData("maintenance-maintenance")]
    [InlineData("same-decision")]
    public async Task Concurrent_operations_on_separate_connections_never_overcommit(string scenario)
    {
        // Repeat each race with fresh equipment, not a shared tracked entity or connection.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var e = await Equipment(5); var first = await Request(e, 4); var second = await Request(e, 4);
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var transactions = new ConcurrentTransactionGate();
            var connections = new ConcurrentBag<Guid>();
            var arrived = 0;
            async Task Run(bool left)
            {
                await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>(
                    SqlFixture.Options(sql.ConnectionString)).AddInterceptors(transactions).Options);
                await db.Database.OpenConnectionAsync();
                connections.Add(((SqlConnection)db.Database.GetDbConnection()).ClientConnectionId);
                if (Interlocked.Increment(ref arrived) == 2) ready.SetResult();
                await ready.Task.WaitAsync(TimeSpan.FromSeconds(30));
                var operation = scenario.Split('-')[left ? 0 : 1];
                if (scenario == "same-decision")
                {
                    var c = Reservations(db);
                    if (left) await c.Approve(first.Id, Version(first));
                    else await c.Reject(first.Id, Version(first), "Concurrent rejection");
                }
                else if (operation == "approve") await Reservations(db).Approve(left ? first.Id : second.Id, Version(left ? first : second));
                else if (operation == "maintenance") await Maintenances(db).Create(new EquipmentMaintenance {
                    EquipmentId = e.Id, Quantity = 4, StartDate = Day, EndDate = Day.AddDays(3), Reason = "Repair" });
                else
                {
                    var edit = new Equipment { Id = e.Id, CategoryId = e.CategoryId, SKU = e.SKU, Name = e.Name,
                        DailyPrice = e.DailyPrice, Currency = "USD", TotalQuantity = 2, IsActive = true };
                    await Equipments(db).Edit(e.Id, edit);
                }
            }
            await Task.WhenAll(Task.Run(() => Run(true)), Task.Run(() => Run(false))).WaitAsync(TimeSpan.FromSeconds(90));
            Assert.Equal(2, connections.Distinct().Count());
            Assert.Equal(2, transactions.Arrivals);
            await using var check = sql.Context();
            var availability = await new EquipmentAvailabilityService(check).GetAsync(e.Id, Day, Day.AddDays(3));
            Assert.True(availability.PeakUnavailableQuantity <= availability.TotalQuantity, scenario);
            if (scenario == "same-decision")
                Assert.Contains((await Reload(first.Id)).Status, new[] { ReservationStatus.Approved, ReservationStatus.Rejected });
            else if (!scenario.Contains("stock")) Assert.Equal(4, availability.PeakUnavailableQuantity);
            else Assert.True(availability.PeakUnavailableQuantity == 4 || availability.TotalQuantity == 2);
        }
    }

    [Fact]
    public async Task SQL_enforces_quantity_dates_unique_lines_and_rowversion()
    {
        var e = await Equipment(); var r = await Request(e);
        await using (var db = sql.Context())
        {
            var tracked = await db.Reservations.FindAsync(r.Id);
            tracked!.CustomerNotes = "New version"; await db.SaveChangesAsync();
        }
        await using (var db = sql.Context())
        {
            db.Attach(r); r.CustomerNotes = "Stale overwrite";
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
        }
        await using (var db = sql.Context())
        {
            var item = Line(e, 0); item.ReservationId = r.Id; db.Add(item);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        await using (var db = sql.Context())
        {
            var item = Line(e, 1); item.ReservationId = r.Id; db.Add(item);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        await using (var db = sql.Context())
        {
            var tracked = await db.Reservations.FindAsync(r.Id); tracked!.EndDate = tracked.StartDate;
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
    }
}

internal sealed class ConcurrentTransactionGate : DbTransactionInterceptor
{
    private readonly TaskCompletionSource bothStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int arrivals;
    public int Arrivals => arrivals;
    public override async ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection,
        TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        if (Interlocked.Increment(ref arrivals) == 2) bothStarted.SetResult();
        // Neither operation may read stock until both real SQL transactions exist.
        await bothStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        return result;
    }
}

internal sealed class MemoryTempData : ITempDataProvider
{
    public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
    public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
}
internal sealed class TestEnvironment : IWebHostEnvironment
{
    public string EnvironmentName { get; set; } = "Development";
    public string ApplicationName { get; set; } = "GearShare.Admin";
    public string WebRootPath { get; set; } = "";
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    public string ContentRootPath { get; set; } = "";
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
