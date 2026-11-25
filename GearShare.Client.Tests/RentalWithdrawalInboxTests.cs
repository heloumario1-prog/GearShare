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
}
