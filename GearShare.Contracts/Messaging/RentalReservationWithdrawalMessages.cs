namespace GearShare.Contracts;

// Client -> Admin: request to withdraw an accepted offer while
// the corresponding reservation has not yet been approved.
public sealed record RentalReservationWithdrawalRequested(
    Guid InquiryId,
    Guid OfferId);

// Admin -> Client: authoritative outcome of the withdrawal request.
public sealed record RentalReservationWithdrawalResolved(
    Guid InquiryId,
    Guid OfferId,
    bool Withdrawn,
    string Reason);
