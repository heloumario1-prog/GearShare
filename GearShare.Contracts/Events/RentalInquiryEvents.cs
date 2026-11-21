namespace GearShare.Contracts;

public sealed record RentalInquiryItem(Guid EquipmentId, int Quantity);

public sealed record RentalInquiryRequested(
    Guid InquiryId,
    string CustomerId,
    string CustomerName,
    string CustomerEmail,
    string CustomerPhone,
    DateOnly StartDate,
    DateOnly EndDate,
    IReadOnlyList<RentalInquiryItem> Items,
    string? CustomerNotes);

public sealed record RentalOfferItem(
    Guid EquipmentId,
    int RequestedQuantity,
    int OfferedQuantity,
    decimal DailyRate,
    decimal LineTotal);

public sealed record RentalMissingItem(
    Guid EquipmentId,
    int MissingQuantity,
    string Reason);

public sealed record RentalOfferPrepared(
    Guid InquiryId,
    Guid OfferId,
    DateTimeOffset ExpiresAtUtc,
    DateOnly StartDate,
    DateOnly EndDate,
    string Currency,
    decimal Total,
    IReadOnlyList<RentalOfferItem> OfferedItems,
    IReadOnlyList<RentalMissingItem> MissingItems);

public sealed record RentalInquiryRejected(
    Guid InquiryId,
    string Reason,
    IReadOnlyList<RentalMissingItem> MissingItems);

public sealed record RentalOfferAccepted(
    Guid InquiryId,
    Guid OfferId,
    DateTimeOffset AcceptedAtUtc);
