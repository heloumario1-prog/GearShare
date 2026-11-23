using System.Text.Json;
using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Contracts;

namespace GearShare.Admin.Services;

public sealed record RentalOfferDecision(
    RentalOfferPrepared? Offer,
    RentalInquiryRejected? Rejection);

public sealed class RentalOfferService(
    SimulatedSupplierAdapter supplier,
    ApplicationDbContext context)
{
    private static readonly JsonSerializerOptions SnapshotJsonOptions =
    MessagingJson.CreateOptions();
    public async Task<RentalOfferDecision> PrepareAsync(
        RentalInquiryRequested inquiry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inquiry);

        var rentalDays = inquiry.EndDate.DayNumber - inquiry.StartDate.DayNumber;

        if (inquiry.StartDate == default || rentalDays is < 1 or > 365)
        {
            return Reject(inquiry.InquiryId,
                "Choose a valid rental period between 1 and 365 days.");
        }

        if (inquiry.Items is null || inquiry.Items.Count == 0 ||
            inquiry.Items.Any(item =>
                item is null ||
                item.EquipmentId == Guid.Empty ||
                item.Quantity is < 1 or > 100_000) ||
            inquiry.Items.Select(item => item.EquipmentId).Distinct().Count()
                != inquiry.Items.Count)
        {
            return Reject(inquiry.InquiryId,
                "Provide unique equipment IDs and quantities between 1 and 100,000.");
        }

        var offeredItems = new List<RentalOfferItem>();
        var missingItems = new List<RentalMissingItem>();

        foreach (var item in inquiry.Items)
        {
            var availability = await supplier.GetAvailabilityAsync(
                item.EquipmentId,
                inquiry.StartDate,
                inquiry.EndDate,
                cancellationToken);

            var offeredQuantity = 0;

            if (availability.DailyRate is decimal dailyRate)
            {
                offeredQuantity = Math.Min(item.Quantity, availability.AvailableQuantity);

                if (offeredQuantity > 0)
                {
                    offeredItems.Add(new RentalOfferItem(
                        item.EquipmentId,
                        item.Quantity,
                        offeredQuantity,
                        dailyRate,
                        dailyRate * offeredQuantity * rentalDays));
                }
            }

            if (offeredQuantity < item.Quantity)
            {
                missingItems.Add(new RentalMissingItem(
                    item.EquipmentId,
                    item.Quantity - offeredQuantity,
                    availability.UnavailableReason ??
                        "Only part of the requested quantity is available."));
            }
        }

        if (offeredItems.Count == 0)
        {
            return new RentalOfferDecision(
                null,
                new RentalInquiryRejected(
                    inquiry.InquiryId,
                    "None of the requested equipment is available.",
                    missingItems));
        }

        var offer = new RentalOfferPrepared(
            inquiry.InquiryId,
            Guid.NewGuid(),
            DateTimeOffset.UtcNow.Add(ContractRules.OfferLifetime),
            inquiry.StartDate,
            inquiry.EndDate,
            ContractRules.Currency,
            offeredItems.Sum(item => item.LineTotal),
            offeredItems,
            missingItems);

        context.RentalOffers.Add(new RentalOffer
        {
            Id = offer.OfferId,
            InquiryId = inquiry.InquiryId,
            ExpiresAtUtc = offer.ExpiresAtUtc,
            InquiryJson = JsonSerializer.Serialize(inquiry, SnapshotJsonOptions),
            OfferJson = JsonSerializer.Serialize(offer, SnapshotJsonOptions)
        });

        await context.SaveChangesAsync(cancellationToken);

        return new RentalOfferDecision(offer, null);
    }

    private static RentalOfferDecision Reject(Guid inquiryId, string reason)
    {
        return new RentalOfferDecision(
            null,
            new RentalInquiryRejected(
                inquiryId,
                reason,
                Array.Empty<RentalMissingItem>()));
    }
}