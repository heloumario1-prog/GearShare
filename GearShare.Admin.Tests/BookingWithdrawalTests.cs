using GearShare.Admin.Models;
using GearShare.Admin.Services.Messaging;
using GearShare.Admin.Data;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class BookingWithdrawalTests(SqlFixture sql)
    : IClassFixture<SqlFixture>
{
    private static readonly string WithdrawalReason =
        "Customer withdrew the request before Admin approval.";

    private async Task<(Guid InquiryId, Guid OfferId)> SeedOfferAsync(
        ReservationStatus? status = null)
    {
        Guid inquiryId = Guid.NewGuid();
        Guid offerId = Guid.NewGuid();

        await using var db = sql.Context();
        db.RentalOffers.Add(new RentalOffer
        {
            Id = offerId,
            InquiryId = inquiryId,
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(1),
            InquiryJson = "{}",
            OfferJson = "{}"
        });

        if (status.HasValue)
        {
            var now = DateTimeOffset.UtcNow;
            db.Reservations.Add(new Reservation
            {
                Id = Guid.NewGuid(),
                AcceptedOfferId = offerId,
                CustomerId = "test-customer",
                CustomerName = "Test Customer",
                CustomerEmail = "test@example.com",
                StartDate = DateOnly.FromDateTime(now.UtcDateTime).AddDays(3),
                EndDate = DateOnly.FromDateTime(now.UtcDateTime).AddDays(5),
                Status = status.Value,
                CreatedAtUtc = now,
                ReviewedAtUtc = status == ReservationStatus.Approved ? now : null,
                ApprovedTotal = status == ReservationStatus.Approved ? 50m : null,
                BookingStatus = status == ReservationStatus.Approved ?
                    BookingStatus.AwaitingPayment : null,
                BookingRevision = status == ReservationStatus.Approved ? 1 : 0
            });
        }
        await db.SaveChangesAsync();
        return (inquiryId, offerId);
    }

    private async Task WithdrawAsync(Guid inquiryId, Guid offerId)
    {
        await using var db = sql.Context();
        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalReservationWithdrawalRequested,
            new RentalReservationWithdrawalRequested(inquiryId, offerId),
            inquiryId);

        await using var tx = await db.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable);

        await new BookingWithdrawalService(
            db, new CatalogueEventService(db))
            .ProcessAsync(envelope);

        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    [Fact]
    public async Task WithdrawBeforeAcceptance_LeavesTombstoneAndNoReservation()
    {
        var (inquiryId, offerId) = await SeedOfferAsync();
        await WithdrawAsync(inquiryId, offerId);

        // Even if the accepted-offer message is delivered later, Admin
        // must not create a reservation for this withdrawn offer.
        await using (var lateAcceptanceDb = sql.Context())
        {
            var accepted = MessageEnvelopes.Create(
                MessageTypes.RentalOfferAccepted,
                new RentalOfferAccepted(
                    inquiryId, offerId, DateTimeOffset.UtcNow),
                inquiryId);
            await new GearShare.Admin.Services.BookingAcceptanceService(
                lateAcceptanceDb,
                new CatalogueEventService(lateAcceptanceDb))
                .ProcessAsync(accepted);
            await lateAcceptanceDb.SaveChangesAsync();
        }

        await using var db = sql.Context();
        var offer = await db.RentalOffers.SingleAsync(x => x.Id == offerId);
        Assert.NotNull(offer.WithdrawnAtUtc);
        Assert.False(await db.Reservations.AnyAsync(
            x => x.AcceptedOfferId == offerId));

        var result = await db.OutboxMessages
            .Where(x => x.MessageType ==
                MessageTypes.RentalReservationWithdrawalResolved)
            .OrderByDescending(x => x.CreatedAtUtc)
            .FirstAsync();

        var envelope =
            MessagingJson.DeserializeEnvelope<RentalReservationWithdrawalResolved>(
                result.PayloadJson);
        Assert.True(envelope.Payload.Withdrawn);

        // Replaying the customer withdrawal stays safe.
        await WithdrawAsync(inquiryId, offerId);
        Assert.Equal(2, await db.OutboxMessages.CountAsync(
            x => x.MessageType ==
                 MessageTypes.RentalReservationWithdrawalResolved &&
                 x.CorrelationId == inquiryId));
    }

    [Fact]
    public async Task WithdrawRequestedReservation_CancelsItBeforeApproval()
    {
        var (inquiryId, offerId) =
            await SeedOfferAsync(ReservationStatus.Requested);

        await WithdrawAsync(inquiryId, offerId);

        await using var db = sql.Context();
        var reservation = await db.Reservations.AsNoTracking()
            .SingleAsync(x => x.AcceptedOfferId == offerId);
        Assert.Equal(ReservationStatus.Cancelled, reservation.Status);
        Assert.Equal(WithdrawalReason, reservation.DecisionReason);
        Assert.Null(reservation.BookingStatus);

        var offer = await db.RentalOffers.SingleAsync(x => x.Id == offerId);
        Assert.NotNull(offer.WithdrawnAtUtc);
    }

    [Fact]
    public async Task AlreadyApprovedBooking_RejectsWithdrawalWithoutChangingBooking()
    {
        var (inquiryId, offerId) =
            await SeedOfferAsync(ReservationStatus.Approved);

        await WithdrawAsync(inquiryId, offerId);

        await using var db = sql.Context();
        var reservation = await db.Reservations.AsNoTracking()
            .SingleAsync(x => x.AcceptedOfferId == offerId);
        Assert.Equal(ReservationStatus.Approved, reservation.Status);
        Assert.Equal(BookingStatus.AwaitingPayment, reservation.BookingStatus);
        Assert.Null((await db.RentalOffers.SingleAsync(
            x => x.Id == offerId)).WithdrawnAtUtc);

        var result = await db.OutboxMessages
            .Where(x => x.MessageType ==
                MessageTypes.RentalReservationWithdrawalResolved)
            .OrderByDescending(x => x.CreatedAtUtc)
            .FirstAsync();

        Assert.False(
            MessagingJson.DeserializeEnvelope<RentalReservationWithdrawalResolved>(
                result.PayloadJson).Payload.Withdrawn);
    }

    [Theory]
    [InlineData(1, 11, true)]
    [InlineData(1, 12, false)]
    [InlineData(2, 23, true)]
    [InlineData(2, 24, false)]
    public async Task AdminCancellationPolicy_UsesRentalDurationAndConfirmationTime(
        int days,
        int elapsedHours,
        bool expected)
    {
        Guid inquiryId = Guid.NewGuid();
        Guid offerId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using var db = sql.Context();
        db.RentalOffers.Add(new RentalOffer
        {
            Id = offerId,
            InquiryId = inquiryId,
            ExpiresAtUtc = now.AddHours(1),
            InquiryJson = "{}",
            OfferJson = "{}"
        });

        var reservation = new Reservation
        {
            Id = Guid.NewGuid(),
            AcceptedOfferId = offerId,
            CustomerId = "test-customer",
            CustomerName = "Test Customer",
            CustomerEmail = "test@example.com",
            Status = ReservationStatus.Approved,
            BookingStatus = BookingStatus.AwaitingPayment,
            BookingRevision = 1,
            ApprovedTotal = 10m,
            ReviewedAtUtc = now.AddHours(-elapsedHours),
            ScheduledPickupAtUtc = now.AddDays(2),
            StartDate = DateOnly.FromDateTime(now.UtcDateTime).AddDays(2),
            EndDate = DateOnly.FromDateTime(now.UtcDateTime).AddDays(2 + days),
            CreatedAtUtc = now.AddHours(-elapsedHours),
            PaymentDueAtUtc = now.AddHours(1)
        };
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync();

        string? error = await new BookingCancellationService(
            db, new CatalogueEventService(db))
            .EligibilityErrorAsync(reservation, now);

        Assert.Equal(expected, error is null);
    }
}
