namespace GearShare.Admin.Models;

public sealed class RentalOffer
{
    public Guid Id { get; init; }

    public Guid InquiryId { get; init; }

    public DateTimeOffset ExpiresAtUtc { get; init; }

    public required string InquiryJson { get; init; }

    public required string OfferJson { get; init; }

    // Prevents late or replayed offer acceptance after withdrawal.
    public DateTimeOffset? WithdrawnAtUtc { get; set; }
}