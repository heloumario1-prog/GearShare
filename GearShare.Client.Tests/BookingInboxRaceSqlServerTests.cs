using System.Text;
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models;
using GearShare.Client.Services.Messaging;
using GearShare.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GearShare.Client.Tests;

/// <summary>
/// SQL Server integration regression test. Set the environment variable
/// GEARSHARE_TEST_SQLSERVER_CONNECTION to a TEST SQL Server instance whose
/// login may create/drop databases. A unique disposable database is used.
/// No RabbitMQ or production database is touched.
/// </summary>
public sealed class BookingInboxRaceSqlServerTests
{
    [Fact]
    public async Task ConcurrentConfirmationAndPaidStatus_DoNotStrandDeferredEvents()
    {
        string? server = Environment.GetEnvironmentVariable(
            "GEARSHARE_TEST_SQLSERVER_CONNECTION");

        if (string.IsNullOrWhiteSpace(server))
        {
            // Explicitly opt in to SQL Server integration tests. Regular unit
            // tests remain runnable without an external database.
            return;
        }

        var builder = new SqlConnectionStringBuilder(server)
        {
            InitialCatalog = "GearShareInboxRace_" +
                             Guid.NewGuid().ToString("N"),
            Pooling = false
        };

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .Options;

        await using (var setup = new ApplicationDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        try
        {
            await VerifyCrossSessionExclusiveLockAsync(options);

            // Different DbContexts and SQL connections process both messages
            // concurrently; either processing order must reach Paid rev 2.
            for (int i = 0; i < 12; i++)
            {
                await VerifyOneConcurrentDeliveryAsync(options);
            }
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task VerifyCrossSessionExclusiveLockAsync(
        DbContextOptions<ApplicationDbContext> options)
    {
        Guid bookingId = Guid.NewGuid();
        Assert.Equal(
            BookingInboxLock.ResourceName(bookingId),
            BookingInboxLock.ResourceName(bookingId));

        await using var first = new ApplicationDbContext(options);
        await using var firstTx = await first.Database.BeginTransactionAsync();
        await BookingInboxLock.AcquireAsync(
            first, bookingId, CancellationToken.None);

        await using var second = new ApplicationDbContext(options);
        await using var secondTx = await second.Database.BeginTransactionAsync();

        Task contender = BookingInboxLock.AcquireAsync(
            second, bookingId, CancellationToken.None);

        await Task.Delay(200);
        Assert.False(contender.IsCompleted);

        await firstTx.CommitAsync();
        await contender;
        await secondTx.CommitAsync();
    }

    private static async Task VerifyOneConcurrentDeliveryAsync(
        DbContextOptions<ApplicationDbContext> options)
    {
        var now = DateTimeOffset.UtcNow;
        Guid inquiryId = Guid.NewGuid();
        Guid bookingId = Guid.NewGuid();
        Guid offerId = Guid.NewGuid();
        Guid equipmentId = Guid.NewGuid();
        string customerId = Guid.NewGuid().ToString("N");

        DateOnly startDate =
            DateOnly.FromDateTime(now.UtcDateTime).AddDays(15);
        DateOnly endDate = startDate.AddDays(2);

        await using (var seed = new ApplicationDbContext(options))
        {
            seed.Users.Add(new IdentityUser
            {
                Id = customerId,
                UserName = customerId,
                NormalizedUserName = customerId.ToUpperInvariant(),
                Email = customerId + "@example.com",
                NormalizedEmail = (customerId + "@example.com").ToUpperInvariant()
            });

            seed.RentalInquiries.Add(new RentalInquiry
            {
                InquiryId = inquiryId,
                SubmissionToken = Guid.NewGuid(),
                CustomerId = customerId,
                CustomerName = "Concurrency Test",
                CustomerEmail = customerId + "@example.com",
                StartDate = startDate,
                EndDate = endDate,
                Status = "OfferAcceptancePending",
                EstimatedTotal = 60m,
                Currency = "USD",
                OutboxMessageId = Guid.NewGuid(),
                SubmittedAtUtc = now.UtcDateTime,
                Items = new List<RentalInquiryLine>
                {
                    new()
                    {
                        EquipmentId = equipmentId,
                        EquipmentName = "Test camera",
                        EquipmentSku = "TEST-CAM",
                        Quantity = 1,
                        EstimatedDailyRate = 30m,
                        EstimatedLineTotal = 60m
                    }
                }
            });

            seed.RentalOffers.Add(new RentalOffer
            {
                OfferId = offerId,
                InquiryId = inquiryId,
                StartDate = startDate,
                EndDate = endDate,
                ExpiresAtUtc = now.AddHours(2).UtcDateTime,
                ReceivedAtUtc = now.AddMinutes(-2).UtcDateTime,
                AcceptedAtUtc = now.AddMinutes(-1).UtcDateTime,
                Total = 60m,
                Currency = "USD",
                OfferedItems = new List<RentalOfferLine>
                {
                    new()
                    {
                        EquipmentId = equipmentId,
                        RequestedQuantity = 1,
                        OfferedQuantity = 1,
                        DailyRate = 30m,
                        LineTotal = 60m
                    }
                }
            });

            await seed.SaveChangesAsync();
        }

        var confirmed = MessageEnvelopes.Create(
            MessageTypes.RentalBookingConfirmed,
            new RentalBookingConfirmed(
                inquiryId,
                offerId,
                bookingId,
                60m,
                "USD",
                now.AddHours(1),
                1,
                new[] { new ConfirmedBookingItem(
                    equipmentId, 1, 30m, 60m) }),
            inquiryId,
            occurredAtUtc: now);

        var paid = MessageEnvelopes.Create(
            MessageTypes.BookingStatusChanged,
            new BookingStatusChanged(
                bookingId,
                BookingStatus.Paid,
                2,
                "Payment approved"),
            inquiryId,
            occurredAtUtc: now.AddSeconds(2));

        byte[] confirmedJson = Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(
                confirmed, MessagingJson.CreateOptions()));
        byte[] paidJson = Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(
                paid, MessagingJson.CreateOptions()));

        var start = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        Task confirmTask = Task.Run(async () =>
        {
            await start.Task;
            await using var db = new ApplicationDbContext(options);
            var rental = new RentalStatusInboxProcessor(
                db, NullLogger<RentalStatusInboxProcessor>.Instance);
            var bookingStatus = new BookingStatusInboxProcessor(
                db, rental, NullLogger<BookingStatusInboxProcessor>.Instance);
            var processor = new RentalBookingInboxProcessor(
                db, bookingStatus, rental,
                NullLogger<RentalBookingInboxProcessor>.Instance);

            await processor.ProcessAsync(
                RoutingKeys.RentalBookingConfirmed,
                confirmedJson,
                CancellationToken.None);
        });

        Task statusTask = Task.Run(async () =>
        {
            await start.Task;
            await using var db = new ApplicationDbContext(options);
            var rental = new RentalStatusInboxProcessor(
                db, NullLogger<RentalStatusInboxProcessor>.Instance);
            var processor = new BookingStatusInboxProcessor(
                db, rental, NullLogger<BookingStatusInboxProcessor>.Instance);

            await processor.ProcessAsync(
                RoutingKeys.BookingStatusChanged,
                paidJson,
                CancellationToken.None);
        });

        start.SetResult();
        await Task.WhenAll(confirmTask, statusTask);

        await using var verify = new ApplicationDbContext(options);
        var booking = await verify.RentalBookings
            .AsNoTracking()
            .SingleAsync(x => x.BookingId == bookingId);

        Assert.Equal(BookingStatus.Paid, booking.Status);
        Assert.Equal(2, booking.Revision);

        Assert.False(await verify.DeferredBookingStatusChanges
            .AnyAsync(x => x.BookingId == bookingId &&
                           x.QuarantinedAtUtc == null));

        Assert.True(await verify.InboxMessages
            .AnyAsync(x => x.MessageId == confirmed.MessageId));
        Assert.True(await verify.InboxMessages
            .AnyAsync(x => x.MessageId == paid.MessageId));
    }
}
