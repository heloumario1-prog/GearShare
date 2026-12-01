using GearShare.Admin.Models;
using GearShare.Admin.Repositories;
using GearShare.Admin.Services;
using GearShare.Contracts;
using Xunit;

namespace GearShare.Admin.Tests;

/// <summary>
/// Compares report figures against a known, hand-calculated set of
/// transactions in a disposable database (one database per test class).
/// </summary>
public sealed class ReportingServiceTests(SqlFixture sql) : IClassFixture<SqlFixture>
{
    private static readonly DateOnly March1 = new(2026, 3, 1);
    private static readonly DateOnly March31 = new(2026, 3, 31);

    private static DateTimeOffset Utc(int month, int day, int hour = 12, int minute = 0, int second = 0) =>
        new(2026, month, day, hour, minute, second, TimeSpan.Zero);

    private async Task<(Reservation Approved, ReservationItem Line)> SeedAsync()
    {
        await using var db = sql.Context();
        var category = new EquipmentCategory { Id = Guid.NewGuid(), Name = "Report category" };
        var camera = new Equipment { Id = Guid.NewGuid(), SKU = "RPT-CAM", Name = "Report Camera", Category = category, TotalQuantity = 20, DailyPrice = 10m };
        var tripod = new Equipment { Id = Guid.NewGuid(), SKU = "RPT-TRI", Name = "Report Tripod", Category = category, TotalQuantity = 20, DailyPrice = 5m };
        db.AddRange(camera, tripod);

        Reservation Make(ReservationStatus status, DateTimeOffset created, Equipment e, int qty)
        {
            var r = new Reservation
            {
                Id = Guid.NewGuid(), CustomerId = "report", CustomerName = "Report customer", CustomerEmail = "report@example.test",
                StartDate = new DateOnly(2026, 6, 1), EndDate = new DateOnly(2026, 6, 3), Status = status, CreatedAtUtc = created,
                ApprovedTotal = status == ReservationStatus.Approved ? 1 : null,
                ReviewedAtUtc = status == ReservationStatus.Approved ? created : null
            };
            r.Items.Add(new ReservationItem { Id = Guid.NewGuid(), EquipmentId = e.Id, EquipmentName = e.Name, EquipmentSKU = e.SKU, Quantity = qty });
            db.Add(r);
            return r;
        }

        var approved = Make(ReservationStatus.Approved, Utc(3, 2), camera, 3);
        var approved2 = Make(ReservationStatus.Approved, Utc(3, 15), tripod, 2);
        Make(ReservationStatus.Cancelled, Utc(3, 20), camera, 1);
        Make(ReservationStatus.Approved, Utc(4, 1, 0), camera, 1); // outside March

        void Pay(decimal amount, PaymentOutcome outcome, DateTimeOffset at, bool reconcile = false, string currency = "USD") =>
            db.Add(new BookingPaymentRecord
            {
                Id = Guid.NewGuid(), BookingId = approved.Id, PaymentAttemptId = Guid.NewGuid(), MessageId = Guid.NewGuid(),
                Amount = amount, Currency = currency, Outcome = outcome, RecordedAtUtc = at,
                RequiresReconciliation = reconcile, ReconciliationReason = reconcile ? "late" : null
            });

        Pay(100.00m, PaymentOutcome.Succeeded, Utc(3, 5));
        Pay(50.50m, PaymentOutcome.Succeeded, Utc(3, 31, 23, 59, 59));   // last second of the range
        Pay(70.00m, PaymentOutcome.Succeeded, Utc(4, 1, 0, 0, 0));       // first second after the range
        Pay(999.00m, PaymentOutcome.Failed, Utc(3, 6));                  // failed: excluded
        Pay(30.00m, PaymentOutcome.Succeeded, Utc(3, 7), reconcile: true); // reconciliation: excluded, counted
        Pay(40.00m, PaymentOutcome.Succeeded, Utc(3, 8), currency: "EUR"); // non-USD: excluded

        Rental Pickup(Reservation r, DateTimeOffset at, int qty)
        {
            var rental = new Rental
            {
                Id = Guid.NewGuid(), ReservationId = r.Id, Status = GearShare.Admin.Models.RentalStatus.PickedUp, PickedUpAtUtc = at, LastChangedAtUtc = at,
                PickedUpByUserId = "staff", PickedUpByName = "Staff", PickupOperationId = Guid.NewGuid(), PickupRequestHash = "hash"
            };
            rental.Items.Add(new RentalItem { Id = Guid.NewGuid(), ReservationItemId = r.Items.Single().Id, PickedUpQuantity = qty });
            db.Add(rental);
            return rental;
        }

        Pickup(approved, Utc(3, 10), 3);
        Pickup(approved2, Utc(3, 11), 2);

        await db.SaveChangesAsync();
        return (approved, approved.Items.Single());
    }

    [Fact]
    public async Task Report_matches_hand_calculated_figures()
    {
        await SeedAsync();
        await using var db = sql.Context();
        var report = await new ReportingService(new ReportingRepository(db)).BuildAsync(March1, March31, CancellationToken.None);

        // 100.00 + 50.50; excludes failed, reconciliation, EUR and the 1 April payment.
        Assert.Equal(150.50m, report.AcceptedPayments);
        Assert.Equal(1, report.ReconciliationCount);

        var month = Assert.Single(report.MonthlyPayments);
        Assert.Equal("2026-03", month.Label);
        Assert.Equal(150.50m, month.Value);

        Assert.Equal(2m, report.Statuses.Single(s => s.Label == "Approved").Value);
        Assert.Equal(1m, report.Statuses.Single(s => s.Label == "Cancelled").Value);
        Assert.Equal(2, report.Statuses.Count);

        Assert.Equal(new[] { ("Report Camera", 3m), ("Report Tripod", 2m) },
            report.Equipment.Select(e => (e.Label, e.Value)).ToArray());
    }

    [Fact]
    public async Task Empty_period_returns_zeroes_and_no_rows()
    {
        await using var db = sql.Context();
        var report = await new ReportingService(new ReportingRepository(db))
            .BuildAsync(new DateOnly(2001, 1, 1), new DateOnly(2001, 1, 31), CancellationToken.None);

        Assert.Equal(0m, report.AcceptedPayments);
        Assert.Equal(0, report.ReconciliationCount);
        Assert.Empty(report.MonthlyPayments);
        Assert.Empty(report.Statuses);
        Assert.Empty(report.Equipment);
    }
}
