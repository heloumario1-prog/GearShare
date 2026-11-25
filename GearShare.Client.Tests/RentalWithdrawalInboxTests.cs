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

public sealed class RentalWithdrawalInboxTests
{
    [Theory]
    [InlineData("WithdrawalPending", true, "Withdrawn")]
    [InlineData("WithdrawalPending", false, "OfferAcceptancePending")]
    [InlineData("BookingConfirmed", false, "BookingConfirmed")]
    public async Task AdminWithdrawalResultUpdatesOnlyEligibleInquiry(
        string originalStatus,
        bool withdrawn,
        string expectedStatus)
    {
        string? server = Environment.GetEnvironmentVariable(
            "GEARSHARE_TEST_SQLSERVER_CONNECTION");
        if (string.IsNullOrWhiteSpace(server))
            return;

        var connection = new SqlConnectionStringBuilder(server)
        {
            InitialCatalog = "GearShareWithdrawal_" + Guid.NewGuid().ToString("N"),
            Pooling = false
        };

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection.ConnectionString).Options;

        await using (var init = new ApplicationDbContext(options))
            await init.Database.EnsureCreatedAsync();

        try
        {
            var inquiryId = Guid.NewGuid();
            var offerId = Guid.NewGuid();
            string customerId = Guid.NewGuid().ToString("N");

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
                    CustomerId = customerId,
                    SubmissionToken = Guid.NewGuid(),
                    CustomerName = "Withdrawal Test",
                    CustomerEmail = customerId + "@example.com",
                    Status = originalStatus,
                    StartDate = new DateOnly(2026, 12, 10),
                    EndDate = new DateOnly(2026, 12, 12),
                    EstimatedTotal = 70m,
                    Currency = "USD",
                    OutboxMessageId = Guid.NewGuid()
                });

                seed.RentalOffers.Add(new RentalOffer
                {
                    OfferId = offerId,
                    InquiryId = inquiryId,
                    StartDate = new DateOnly(2026, 12, 10),
                    EndDate = new DateOnly(2026, 12, 12),
                    ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
                    ReceivedAtUtc = DateTime.UtcNow.AddMinutes(-2),
                    AcceptedAtUtc = DateTime.UtcNow.AddMinutes(-1),
                    Total = 70m,
                    Currency = "USD"
                });
                await seed.SaveChangesAsync();
            }

            var response = MessageEnvelopes.Create(
                MessageTypes.RentalReservationWithdrawalResolved,
                new RentalReservationWithdrawalResolved(
                    inquiryId, offerId, withdrawn,
                    withdrawn ? "Withdrawn before approval." : "Already approved."),
                inquiryId);

            var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
                response, MessagingJson.CreateOptions()));

            async Task ProcessAsync()
            {
                await using var db = new ApplicationDbContext(options);
                await new RentalReservationWithdrawalInboxProcessor(
                    db,
                    NullLogger<RentalReservationWithdrawalInboxProcessor>.Instance)
                    .ProcessAsync(
                        RoutingKeys.RentalReservationWithdrawalResolved,
                        body, CancellationToken.None);
            }

            await ProcessAsync();
            await ProcessAsync(); // transport duplicate

            await using var verify = new ApplicationDbContext(options);
            var saved = await verify.RentalInquiries.AsNoTracking()
                .SingleAsync(x => x.InquiryId == inquiryId);

            Assert.Equal(expectedStatus, saved.Status);
            Assert.Equal(1, await verify.InboxMessages.CountAsync(
                x => x.MessageId == response.MessageId));

            if (!withdrawn && originalStatus == "WithdrawalPending")
                Assert.Equal("Already approved.", saved.BookingRejectionReason);
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApprovalWinningWithdrawalRace_PreservesConfirmedBooking(
        bool bookingConfirmationFirst)
    {
        string? server = Environment.GetEnvironmentVariable(
            "GEARSHARE_TEST_SQLSERVER_CONNECTION");
        if (string.IsNullOrWhiteSpace(server))
            return;

        var connection = new SqlConnectionStringBuilder(server)
        {
            InitialCatalog = "GearShareWithdrawalRace_" +
                             Guid.NewGuid().ToString("N"),
            Pooling = false
        };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection.ConnectionString).Options;

        await using (var init = new ApplicationDbContext(options))
            await init.Database.EnsureCreatedAsync();

        try
        {
            var now = DateTimeOffset.UtcNow;
            Guid inquiryId = Guid.NewGuid();
            Guid offerId = Guid.NewGuid();
            Guid bookingId = Guid.NewGuid();
            Guid equipmentId = Guid.NewGuid();
            string customerId = Guid.NewGuid().ToString("N");
            var startDate = DateOnly.FromDateTime(now.UtcDateTime).AddDays(4);
            var endDate = startDate.AddDays(2);

            await using (var seed = new ApplicationDbContext(options))
            {
                seed.Users.Add(new IdentityUser
                {
                    Id = customerId, UserName = customerId,
                    NormalizedUserName = customerId.ToUpperInvariant(),
                    Email = customerId + "@example.com",
                    NormalizedEmail = (customerId + "@example.com").ToUpperInvariant()
                });
                seed.RentalInquiries.Add(new RentalInquiry
                {
                    InquiryId = inquiryId,
                    CustomerId = customerId,
                    CustomerName = "Race Test",
                    CustomerEmail = customerId + "@example.com",
                    SubmissionToken = Guid.NewGuid(),
                    Status = "WithdrawalPending",
                    StartDate = startDate,
                    EndDate = endDate,
                    EstimatedTotal = 70m,
                    Currency = "USD",
                    OutboxMessageId = Guid.NewGuid(),
                    Items = new List<RentalInquiryLine>
                    {
                        new()
                        {
                            EquipmentId = equipmentId,
                            EquipmentName = "Camera",
                            EquipmentSku = "TEST-CAM",
                            Quantity = 1,
                            EstimatedDailyRate = 35m,
                            EstimatedLineTotal = 70m
                        }
                    }
                });
                seed.RentalOffers.Add(new RentalOffer
                {
                    OfferId = offerId,
                    InquiryId = inquiryId,
                    StartDate = startDate,
                    EndDate = endDate,
                    ReceivedAtUtc = now.AddMinutes(-3).UtcDateTime,
                    AcceptedAtUtc = now.AddMinutes(-2).UtcDateTime,
                    ExpiresAtUtc = now.AddMinutes(15).UtcDateTime,
                    Total = 70m,
                    Currency = "USD",
                    OfferedItems = new List<RentalOfferLine>
                    {
                        new()
                        {
                            EquipmentId = equipmentId,
                            RequestedQuantity = 1,
                            OfferedQuantity = 1,
                            DailyRate = 35m,
                            LineTotal = 70m
                        }
                    }
                });
                await seed.SaveChangesAsync();
            }

            var confirmation = MessageEnvelopes.Create(
                MessageTypes.RentalBookingConfirmed,
                new RentalBookingConfirmed(
                    inquiryId, offerId, bookingId,
                    70m, "USD", now.AddMinutes(30), 1,
                    new[] { new ConfirmedBookingItem(
                        equipmentId, 1, 35m, 70m) }),
                inquiryId, occurredAtUtc: now);

            var deniedWithdrawal = MessageEnvelopes.Create(
                MessageTypes.RentalReservationWithdrawalResolved,
                new RentalReservationWithdrawalResolved(
                    inquiryId, offerId, false,
                    "Admin already approved the booking."),
                inquiryId, occurredAtUtc: now.AddSeconds(1));

            async Task ApplyConfirmationAsync()
            {
                await using var db = new ApplicationDbContext(options);
                var rental = new RentalStatusInboxProcessor(
                    db, NullLogger<RentalStatusInboxProcessor>.Instance);
                var statuses = new BookingStatusInboxProcessor(
                    db, rental, NullLogger<BookingStatusInboxProcessor>.Instance);
                var processor = new RentalBookingInboxProcessor(
                    db, statuses, rental,
                    NullLogger<RentalBookingInboxProcessor>.Instance);
                await processor.ProcessAsync(
                    RoutingKeys.RentalBookingConfirmed,
                    Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
                        confirmation, MessagingJson.CreateOptions())),
                    CancellationToken.None);
            }

            async Task ApplyWithdrawalResultAsync()
            {
                await using var db = new ApplicationDbContext(options);
                var processor = new RentalReservationWithdrawalInboxProcessor(
                    db,
                    NullLogger<RentalReservationWithdrawalInboxProcessor>.Instance);
                await processor.ProcessAsync(
                    RoutingKeys.RentalReservationWithdrawalResolved,
                    Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
                        deniedWithdrawal, MessagingJson.CreateOptions())),
                    CancellationToken.None);
            }

            if (bookingConfirmationFirst)
            {
                await ApplyConfirmationAsync();
                await ApplyWithdrawalResultAsync();
            }
            else
            {
                await ApplyWithdrawalResultAsync();
                await ApplyConfirmationAsync();
            }

            await using var verify = new ApplicationDbContext(options);
            Assert.Equal(
                "BookingConfirmed",
                (await verify.RentalInquiries.AsNoTracking()
                    .SingleAsync(x => x.InquiryId == inquiryId)).Status);

            Assert.Equal(
                BookingStatus.AwaitingPayment,
                (await verify.RentalBookings.AsNoTracking()
                    .SingleAsync(x => x.BookingId == bookingId)).Status);

            Assert.Equal(2, await verify.InboxMessages.CountAsync(
                x => x.MessageId == confirmation.MessageId ||
                     x.MessageId == deniedWithdrawal.MessageId));
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

}
