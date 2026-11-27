using System.Text;
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models;
using GearShare.Client.Services;
using GearShare.Client.Services.Messaging;
using GearShare.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GearShare.Client.Tests;

public sealed class RentalCancellationOrderingTests
{
    [Theory]
    [InlineData(BookingStatus.Expired, true, "Payment expired.")]
    [InlineData(BookingStatus.Expired, false, "Payment expired.")]
    [InlineData(BookingStatus.Cancelled, true, "Payment failed.")]
    [InlineData(BookingStatus.Cancelled, false, "Payment failed.")]
    public async Task Terminal_status_and_cancellation_rejection_are_order_independent(
        BookingStatus terminalStatus,
        bool statusFirst,
        string terminalReason)
    {
        // Opt-in SQL Server test; never touches the real Client database.
        // Set GEARSHARE_TEST_SQLSERVER_CONNECTION to a test SQL instance
        // whose login can create and drop databases.
        string? connection = Environment.GetEnvironmentVariable(
            "GEARSHARE_TEST_SQLSERVER_CONNECTION");

        if (string.IsNullOrWhiteSpace(connection))
            return;

        var sql = new SqlConnectionStringBuilder(connection)
        {
            InitialCatalog = "GearShareCancellation_" +
                             Guid.NewGuid().ToString("N"),
            Pooling = false
        };

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(sql.ConnectionString)
            .Options;

        await using (var setup = new ApplicationDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        try
        {
            Guid inquiryId = Guid.NewGuid();
            Guid offerId = Guid.NewGuid();
            Guid bookingId = Guid.NewGuid();
            var now = DateTimeOffset.UtcNow;

            await using (var seed = new ApplicationDbContext(options))
            {
                string customerId = Guid.NewGuid().ToString("N");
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
                    CustomerName = "Cancellation Test",
                    CustomerEmail = customerId + "@example.com",
                    StartDate = new DateOnly(2026, 12, 10),
                    EndDate = new DateOnly(2026, 12, 12),
                    Status = "BookingConfirmed",
                    EstimatedTotal = 60m,
                    Currency = "USD",
                    OutboxMessageId = Guid.NewGuid(),
                    SubmittedAtUtc = now.AddMinutes(-15).UtcDateTime
                });

                seed.RentalOffers.Add(new RentalOffer
                {
                    OfferId = offerId,
                    InquiryId = inquiryId,
                    StartDate = new DateOnly(2026, 12, 10),
                    EndDate = new DateOnly(2026, 12, 12),
                    ExpiresAtUtc = now.AddMinutes(5).UtcDateTime,
                    ReceivedAtUtc = now.AddMinutes(-10).UtcDateTime,
                    AcceptedAtUtc = now.AddMinutes(-8).UtcDateTime,
                    Total = 60m,
                    Currency = "USD"
                });

                seed.RentalBookings.Add(new RentalBooking
                {
                    BookingId = bookingId,
                    InquiryId = inquiryId,
                    OfferId = offerId,
                    Total = 60m,
                    Currency = "USD",
                    Status = BookingStatus.AwaitingPayment,
                    Revision = 1,
                    ConfirmedAtUtc = now.AddMinutes(-7).UtcDateTime,
                    PaymentDueAtUtc = now.AddMinutes(23).UtcDateTime
                });

                seed.RentalCancellationRequests.Add(
                    new RentalCancellationRequest
                    {
                        BookingId = bookingId,
                        OutboxMessageId = Guid.NewGuid(),
                        RequestedAtUtc = now.AddMinutes(-2).UtcDateTime
                    });

                await seed.SaveChangesAsync();
            }

            var rejected = MessageEnvelopes.Create(
                MessageTypes.RentalCancellationRejected,
                new RentalCancellationRejected(
                    bookingId, "Booking closed before cancellation decision."),
                inquiryId,
                occurredAtUtc: now);

            var terminal = MessageEnvelopes.Create(
                MessageTypes.BookingStatusChanged,
                new BookingStatusChanged(
                    bookingId, terminalStatus, 2, terminalReason),
                inquiryId,
                occurredAtUtc: now.AddSeconds(1));

            byte[] rejectionBody = Encoding.UTF8.GetBytes(
                JsonSerializer.Serialize(
                    rejected, MessagingJson.CreateOptions()));
            byte[] statusBody = Encoding.UTF8.GetBytes(
                JsonSerializer.Serialize(
                    terminal, MessagingJson.CreateOptions()));

            async Task ApplyRejectionAsync()
            {
                await using var db = new ApplicationDbContext(options);
                var processor = new RentalCancellationInboxProcessor(
                    db, NullLogger<RentalCancellationInboxProcessor>.Instance);
                await processor.ProcessAsync(
                    RoutingKeys.RentalCancellationRejected,
                    rejectionBody, CancellationToken.None);
            }

            async Task ApplyStatusAsync()
            {
                await using var db = new ApplicationDbContext(options);
                var rental = new RentalStatusInboxProcessor(
                    db, NullLogger<RentalStatusInboxProcessor>.Instance);
                var processor = new BookingStatusInboxProcessor(
                    db, rental, NullLogger<BookingStatusInboxProcessor>.Instance);
                await processor.ProcessAsync(
                    RoutingKeys.BookingStatusChanged,
                    statusBody, CancellationToken.None);
            }

            if (statusFirst)
            {
                await ApplyStatusAsync();
                await ApplyRejectionAsync();
            }
            else
            {
                await ApplyRejectionAsync();
                await ApplyStatusAsync();
            }

            // Transport duplicate (same MessageId) must not change state.
            await ApplyRejectionAsync();

            // A semantic duplicate with a new MessageId and the same
            // resolution is also safe and idempotent.
            var equivalent = MessageEnvelopes.Create(
                MessageTypes.RentalCancellationRejected,
                rejected.Payload, inquiryId, occurredAtUtc: now.AddSeconds(2));
            await using (var duplicateDb = new ApplicationDbContext(options))
            {
                var duplicateProcessor = new RentalCancellationInboxProcessor(
                    duplicateDb,
                    NullLogger<RentalCancellationInboxProcessor>.Instance);
                await duplicateProcessor.ProcessAsync(
                    RoutingKeys.RentalCancellationRejected,
                    Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
                        equivalent, MessagingJson.CreateOptions())),
                    CancellationToken.None);
            }

            // A new message that contradicts the saved rejection must fail.
            var conflicting = MessageEnvelopes.Create(
                MessageTypes.RentalCancellationRejected,
                new RentalCancellationRejected(
                    bookingId, "Conflicting resolution."),
                inquiryId, occurredAtUtc: now.AddSeconds(3));
            await using (var conflictDb = new ApplicationDbContext(options))
            {
                var conflictProcessor = new RentalCancellationInboxProcessor(
                    conflictDb,
                    NullLogger<RentalCancellationInboxProcessor>.Instance);
                await Assert.ThrowsAsync<JsonException>(() =>
                    conflictProcessor.ProcessAsync(
                        RoutingKeys.RentalCancellationRejected,
                        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
                            conflicting, MessagingJson.CreateOptions())),
                        CancellationToken.None));
            }

            await using var verify = new ApplicationDbContext(options);
            var booking = await verify.RentalBookings.AsNoTracking()
                .SingleAsync(x => x.BookingId == bookingId);
            var request = await verify.RentalCancellationRequests.AsNoTracking()
                .SingleAsync(x => x.BookingId == bookingId);

            Assert.Equal(terminalStatus, booking.Status);
            Assert.Equal(2, booking.Revision);
            Assert.Equal(terminalReason, booking.StatusReason);
            Assert.Equal(now.UtcDateTime, request.RejectedAtUtc);
            Assert.Equal(
                "Booking closed before cancellation decision.",
                request.RejectionReason);
            Assert.Equal(3, await verify.InboxMessages.CountAsync(
                x => x.MessageId == rejected.MessageId ||
                     x.MessageId == terminal.MessageId ||
                     x.MessageId == equivalent.MessageId));
            Assert.False(await verify.InboxMessages.AnyAsync(
                x => x.MessageId == conflicting.MessageId));

            var expectedDisplay = terminalStatus == BookingStatus.Expired
                ? CancellationRequestDisplayState.BookingExpired
                : CancellationRequestDisplayState.PaymentFailed;
            Assert.Equal(expectedDisplay,
                RentalCancellationPresentation.GetState(booking, request));
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    [Theory]
    [InlineData(BookingStatus.Expired, null, false,
        CancellationRequestDisplayState.BookingExpired)]
    [InlineData(BookingStatus.Expired, null, true,
        CancellationRequestDisplayState.BookingExpired)]
    [InlineData(BookingStatus.Cancelled, "Payment failed.", false,
        CancellationRequestDisplayState.PaymentFailed)]
    [InlineData(BookingStatus.Cancelled, "Payment failed.", true,
        CancellationRequestDisplayState.PaymentFailed)]
    [InlineData(BookingStatus.Cancelled, "Customer cancellation approved.", false,
        CancellationRequestDisplayState.Approved)]
    [InlineData(BookingStatus.Paid, null, true,
        CancellationRequestDisplayState.Rejected)]
    [InlineData(BookingStatus.Paid, null, false,
        CancellationRequestDisplayState.Pending)]
    public void Details_display_does_not_confuse_terminal_status_with_cancellation_approval(
        BookingStatus bookingStatus,
        string? statusReason,
        bool hasRejection,
        CancellationRequestDisplayState expected)
    {
        var booking = new RentalBooking
        {
            Status = bookingStatus,
            StatusReason = statusReason
        };
        var request = new RentalCancellationRequest
        {
            RejectedAtUtc = hasRejection ? DateTime.UtcNow : null
        };

        Assert.Equal(expected,
            RentalCancellationPresentation.GetState(booking, request));
    }
}
