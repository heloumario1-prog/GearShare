using System.Data;
using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Services;

public sealed class BookingExpirationService(
    IServiceScopeFactory scopeFactory,
    ILogger<BookingExpirationService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ExpireBookingsAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Could not process expired bookings.");
            }

            await Task.Delay(
                TimeSpan.FromSeconds(15),
                stoppingToken);
        }
    }

    private async Task ExpireBookingsAsync(
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var paymentService = scope.ServiceProvider
            .GetRequiredService<BookingPaymentService>();

        await using var transaction =
            await context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

        var now = DateTimeOffset.UtcNow;

        var expiredBookings = await context.Reservations
            .Where(r =>
                r.BookingStatus ==
                    BookingStatus.AwaitingPayment &&
                r.Status == ReservationStatus.Approved &&
                r.PaymentDueAtUtc.HasValue &&
                r.PaymentDueAtUtc.Value <= now)
            .OrderBy(r => r.PaymentDueAtUtc)
            .Take(50)
            .ToListAsync(cancellationToken);

        foreach (var reservation in expiredBookings)
        {
            paymentService.Expire(
                reservation,
                reservation.Id);
        }

        await context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        if (expiredBookings.Count > 0)
        {
            logger.LogInformation(
                "Expired {Count} unpaid bookings.",
                expiredBookings.Count);
        }
    }
}