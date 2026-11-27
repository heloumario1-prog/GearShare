namespace GearShare.Contracts;

public static class MessageTypes
{
    public const string CatalogSyncRequested = nameof(CatalogSyncRequested);
    public const string RentalInquiryRequested = nameof(RentalInquiryRequested);
    public const string RentalOfferAccepted = nameof(RentalOfferAccepted);
    public const string RentalCancellationRequested = nameof(RentalCancellationRequested);
    public const string PaymentResultRecorded = nameof(PaymentResultRecorded);
    public const string RentalReservationWithdrawalRequested = nameof(RentalReservationWithdrawalRequested);

    public const string CategoryUpserted = nameof(CategoryUpserted);
    public const string EquipmentUpserted = nameof(EquipmentUpserted);
    public const string CatalogSyncCompleted = nameof(CatalogSyncCompleted);
    public const string RentalOfferPrepared = nameof(RentalOfferPrepared);
    public const string RentalInquiryRejected = nameof(RentalInquiryRejected);
    public const string RentalBookingConfirmed = nameof(RentalBookingConfirmed);
    public const string RentalBookingRejected = nameof(RentalBookingRejected);
    public const string RentalCancellationRejected = nameof(RentalCancellationRejected);
    public const string RentalReservationWithdrawalResolved = nameof(RentalReservationWithdrawalResolved);
    public const string BookingStatusChanged = nameof(BookingStatusChanged);
    public const string RentalStatusChanged = nameof(RentalStatusChanged);
}
