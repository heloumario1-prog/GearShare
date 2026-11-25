using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Services.Messaging;

/// <summary>
/// Applies Admin's authoritative response without rolling back a
/// booking confirmation delivered before the withdrawal result.
/// </summary>
public sealed class RentalReservationWithdrawalInboxProcessor(
    ApplicationDbContext db,
    ILogger<RentalReservationWithdrawalInboxProcessor> logger)
{
    public async Task ProcessAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        CancellationToken ct)
    {
        if (routingKey != RoutingKeys.RentalReservationWithdrawalResolved)
            throw new NotSupportedException(
                $"Unsupported withdrawal event: {routingKey}");

        var envelope =
            MessagingJson.DeserializeEnvelope<RentalReservationWithdrawalResolved>(
                body.Span);
        var value = envelope.Payload;

        if (envelope.MessageId == Guid.Empty ||
            envelope.CorrelationId == Guid.Empty ||
            envelope.CorrelationId != value.InquiryId ||
            envelope.SchemaVersion != ContractRules.SchemaVersion ||
            envelope.MessageType != MessageTypes.RentalReservationWithdrawalResolved ||
            envelope.OccurredAtUtc.Offset != TimeSpan.Zero ||
            value.InquiryId == Guid.Empty ||
            value.OfferId == Guid.Empty ||
            string.IsNullOrWhiteSpace(value.Reason) ||
            value.Reason.Length > 1000)
        {
            throw new JsonException("Invalid reservation withdrawal result.");
        }

        await using var transaction =
            await db.Database.BeginTransactionAsync(ct);

        if (await db.InboxMessages.AnyAsync(
                x => x.MessageId == envelope.MessageId, ct))
        {
            logger.LogInformation(
                "Duplicate withdrawal result ignored: {MessageId}",
                envelope.MessageId);
            return;
        }

        var inquiry = await db.RentalInquiries
            .SingleOrDefaultAsync(x => x.InquiryId == value.InquiryId, ct);
        var offer = await db.RentalOffers
            .SingleOrDefaultAsync(x => x.OfferId == value.OfferId &&
                                       x.InquiryId == value.InquiryId, ct);

        if (inquiry is null || offer is null)
            throw new JsonException(
                "Withdrawal result references unknown inquiry or offer.");

        if (value.Withdrawn)
        {
            if (inquiry.Status is "WithdrawalPending" or "BookingRejected")
            {
                // A rejected acceptance followed by a successful withdrawal
                // still leaves no active booking, regardless of event order.
                inquiry.Status = "Withdrawn";
                inquiry.BookingRejectionReason = null;
            }
            else if (inquiry.Status != "Withdrawn")
            {
                // A confirmed booking cannot be undone by a late response.
                throw new JsonException(
                    "Conflicting withdrawal resolution after another decision.");
            }
        }
        else if (inquiry.Status == "WithdrawalPending")
        {
            // Admin approved/rejected the reservation before withdrawal.
            // An authoritative booking event may still be in transit.
            inquiry.Status = "OfferAcceptancePending";
            inquiry.BookingRejectionReason = value.Reason.Trim();
        }

        db.InboxMessages.Add(new InboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            MessageType = envelope.MessageType,
            ProcessedAtUtc = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
