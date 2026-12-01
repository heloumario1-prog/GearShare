using GearShare.Admin.Repositories;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;
namespace GearShare.Admin.Services;
public record ReportRow(string Label, decimal Value);
public record OperationsReport(DateOnly From, DateOnly To, decimal AcceptedPayments, int ReconciliationCount, List<ReportRow> Statuses, List<ReportRow> MonthlyPayments, List<ReportRow> Equipment);
public sealed class ReportingService(IReportingRepository repository)
{
    public async Task<OperationsReport> BuildAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var end = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var payments = repository.Payments.Where(p => p.RecordedAtUtc >= start && p.RecordedAtUtc < end);
        var accepted = await payments.Where(p => p.Outcome == PaymentOutcome.Succeeded && !p.RequiresReconciliation && p.Currency == "USD")
            .Select(p => new { p.Amount, p.RecordedAtUtc }).ToListAsync(ct);
        var reconciliation = await payments.CountAsync(p => p.RequiresReconciliation, ct);
        var statuses = await repository.Reservations.Where(r => r.CreatedAtUtc >= start && r.CreatedAtUtc < end)
            .GroupBy(r => r.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync(ct);
        var equipment = await repository.RentalItems.Where(r => r.Rental!.PickedUpAtUtc >= start && r.Rental.PickedUpAtUtc < end)
            .GroupBy(r => r.ReservationItem!.EquipmentName).Select(g => new { Name = g.Key, Count = g.Sum(x => (long)x.PickedUpQuantity) })
            .OrderByDescending(x => x.Count).ThenBy(x => x.Name).Take(20).ToListAsync(ct);
        return new(from, to, accepted.Sum(p => p.Amount), reconciliation,
            statuses.Select(x => new ReportRow(x.Status.ToString(), x.Count)).ToList(),
            accepted.GroupBy(x => x.RecordedAtUtc.UtcDateTime.ToString("yyyy-MM")).OrderBy(g => g.Key).Select(g => new ReportRow(g.Key, g.Sum(x => x.Amount))).ToList(),
            equipment.Select(x => new ReportRow(x.Name, x.Count)).ToList());
    }
}
