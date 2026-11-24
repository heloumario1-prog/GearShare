
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models;
using GearShare.Client.Models.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Services.Messaging;

public sealed class RentalOfferInboxProcessor(
    ApplicationDbContext db,
    ILogger<RentalOfferInboxProcessor> logger)
{
    public async Task ProcessAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken)
    {
        switch (routingKey)
        {
            case RoutingKeys.RentalOfferPrepared:
                await ProcessEnvelopeAsync(
                    MessagingJson.DeserializeEnvelope<RentalOfferPrepared>(
                        body.Span),
                    MessageTypes.RentalOfferPrepared,
                    HandleOfferAsync,
                    cancellationToken);
                break;

            case RoutingKeys.RentalInquiryRejected:
                await ProcessEnvelopeAsync(
                    MessagingJson.DeserializeEnvelope<RentalInquiryRejected>(
                        body.Span),
                    MessageTypes.RentalInquiryRejected,
                    HandleRejectionAsync,
                    cancellationToken);
                break;

            default:
                throw new NotSupportedException(
                    $"Unsupported rental event: {routingKey}");
        }
    }

    private async Task ProcessEnvelopeAsync<T>(
        MessageEnvelope<T> envelope,
        string expectedType,
        Func<T, CancellationToken, Task> handler,
        CancellationToken ct)
    {
        Guid inquiryId = envelope.Payload switch
        {
            RentalOfferPrepared offer => offer.InquiryId,
            RentalInquiryRejected rejected => rejected.InquiryId,
            _ => Guid.Empty
        };

        if (envelope.MessageId == Guid.Empty ||
            inquiryId == Guid.Empty ||
            envelope.CorrelationId != inquiryId ||
            envelope.SchemaVersion != ContractRules.SchemaVersion ||
            envelope.MessageType != expectedType ||
            envelope.OccurredAtUtc.Offset != TimeSpan.Zero)
        {
            throw new JsonException("Invalid rental event envelope.");
        }

        await using var transaction =
            await db.Database.BeginTransactionAsync(ct);

        if (await db.InboxMessages.AnyAsync(
            x => x.MessageId == envelope.MessageId, ct))
        {
            logger.LogInformation(
                "Duplicate rental event ignored: {MessageId}",
                envelope.MessageId);
            return;
        }

        await handler(envelope.Payload, ct);

        db.InboxMessages.Add(new InboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            MessageType = envelope.MessageType,
            ProcessedAtUtc = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        logger.LogInformation(
            "Processed rental event {Type} / {MessageId}",
            expectedType,
            envelope.MessageId);
    }

    private async Task HandleOfferAsync(
        RentalOfferPrepared value,
        CancellationToken ct)
    {
        var inquiry = await db.RentalInquiries
            .Include(x => x.Items)
            .SingleOrDefaultAsync(
                x => x.InquiryId == value.InquiryId, ct);

        if (inquiry is null)
        {
            throw new JsonException(
                "Offer references an unknown inquiry.");
        }

        ValidateOffer(value, inquiry);

        var existing = await db.RentalOffers
            .FirstOrDefaultAsync(
                x => x.InquiryId == inquiry.InquiryId, ct);

        if (existing is not null &&
            existing.OfferId == value.OfferId)
        {
            return;
        }

        if (existing is not null ||
            inquiry.Status != "PendingOffer")
        {
            throw new JsonException(
                "Conflicting offer or inquiry state.");
        }

        db.RentalOffers.Add(new RentalOffer
        {
            OfferId = value.OfferId,
            InquiryId = value.InquiryId,
            StartDate = value.StartDate,
            EndDate = value.EndDate,
            ExpiresAtUtc = value.ExpiresAtUtc.UtcDateTime,
            Total = value.Total,
            Currency = value.Currency,
            ReceivedAtUtc = DateTime.UtcNow,

            OfferedItems = value.OfferedItems
                .Select(x => new RentalOfferLine
                {
                    EquipmentId = x.EquipmentId,
                    RequestedQuantity = x.RequestedQuantity,
                    OfferedQuantity = x.OfferedQuantity,
                    DailyRate = x.DailyRate,
                    LineTotal = x.LineTotal
                }).ToList(),

            MissingItems = value.MissingItems
                .Select(x => new RentalOfferMissingLine
                {
                    EquipmentId = x.EquipmentId,
                    MissingQuantity = x.MissingQuantity,
                    Reason = x.Reason
                }).ToList()
        });

        inquiry.Status = "OfferReady";
    }

    private async Task HandleRejectionAsync(
        RentalInquiryRejected value,
        CancellationToken ct)
    {
        var inquiry = await db.RentalInquiries
            .Include(x => x.Items)
            .SingleOrDefaultAsync(
                x => x.InquiryId == value.InquiryId, ct);

        if (inquiry is null ||
            string.IsNullOrWhiteSpace(value.Reason) ||
            value.Reason.Length > 1000)
        {
            throw new JsonException(
                "Invalid rental inquiry rejection.");
        }

        var seen = new HashSet<Guid>();

        foreach (var missing in value.MissingItems)
        {
            if (missing.EquipmentId == Guid.Empty ||
                missing.MissingQuantity <= 0 ||
                string.IsNullOrWhiteSpace(missing.Reason) ||
                missing.Reason.Length > 500 ||
                !seen.Add(missing.EquipmentId))
            {
                throw new JsonException(
                    "Invalid or repeated missing equipment.");
            }

            var requested = inquiry.Items.FirstOrDefault(
                x => x.EquipmentId == missing.EquipmentId);

            if (requested is null ||
                missing.MissingQuantity > requested.Quantity)
            {
                throw new JsonException(
                    "Rejection contains an invalid equipment quantity.");
            }
        }

        // A late rejection must not undo an accepted offer.
        if (inquiry.Status != "PendingOffer")
        {
            logger.LogWarning(
                "Ignoring stale rejection for inquiry {InquiryId}",
                inquiry.InquiryId);
            return;
        }

        inquiry.Status = "Rejected";
        inquiry.RejectionReason = value.Reason;
    }

    private static void ValidateOffer(
        RentalOfferPrepared value,
        RentalInquiry inquiry)
    {
        if (value.OfferId == Guid.Empty ||
            value.InquiryId != inquiry.InquiryId ||
            value.StartDate != inquiry.StartDate ||
            value.EndDate != inquiry.EndDate ||
            value.ExpiresAtUtc.Offset != TimeSpan.Zero ||
            value.Currency != ContractRules.Currency ||
            value.OfferedItems.Count == 0 ||
            value.Total <= 0)
        {
            throw new JsonException(
                "Offer identity, dates, currency, or total is invalid.");
        }

        int days = inquiry.EndDate.DayNumber -
                   inquiry.StartDate.DayNumber;

        var requested = inquiry.Items.ToDictionary(
            x => x.EquipmentId,
            x => x.Quantity);

        var offered = new Dictionary<Guid, int>();
        var missing = new Dictionary<Guid, int>();

        decimal calculatedTotal = 0;

        try
        {
            foreach (var line in value.OfferedItems)
            {
                if (!requested.TryGetValue(
                        line.EquipmentId, out int quantity) ||
                    !offered.TryAdd(
                        line.EquipmentId, line.OfferedQuantity) ||
                    line.RequestedQuantity != quantity ||
                    line.OfferedQuantity <= 0 ||
                    line.OfferedQuantity > quantity ||
                    line.DailyRate <= 0)
                {
                    throw new JsonException(
                        "Invalid or duplicated offered equipment.");
                }

                decimal expectedLine = checked(
                    line.DailyRate * line.OfferedQuantity * days);

                if (line.LineTotal != expectedLine)
                {
                    throw new JsonException(
                        "Offered line total does not match its rate.");
                }

                calculatedTotal = checked(
                    calculatedTotal + line.LineTotal);
            }
        }
        catch (OverflowException ex)
        {
            throw new JsonException(
                "Offer monetary calculation overflow.", ex);
        }

        foreach (var line in value.MissingItems)
        {
            if (!requested.TryGetValue(
                    line.EquipmentId, out int quantity) ||
                !missing.TryAdd(
                    line.EquipmentId, line.MissingQuantity) ||
                line.MissingQuantity < 1 ||
                line.MissingQuantity > quantity ||
                string.IsNullOrWhiteSpace(line.Reason) ||
                line.Reason.Length > 500)
            {
                throw new JsonException(
                    "Invalid or duplicated unavailable equipment.");
            }
        }

        foreach (var item in requested)
        {
            offered.TryGetValue(item.Key, out int offeredQuantity);
            missing.TryGetValue(item.Key, out int missingQuantity);

            if (offeredQuantity + missingQuantity != item.Value)
            {
                throw new JsonException(
                    "Offered and missing quantities do not match the inquiry.");
            }
        }

        if (calculatedTotal != value.Total)
        {
            throw new JsonException(
                "Offer total does not match its line totals.");
        }
    }
}