namespace GearShare.Contracts;

public static class RoutingKeys
{
    // Client -> Admin
    public const string CatalogSyncRequested = "client.catalog.sync-requested";
    public const string RentalInquiryRequested = "client.rental.inquiry-requested";
    public const string RentalOfferAccepted = "client.rental.offer-accepted";
    public const string RentalCancellationRequested = "client.rental.cancel-requested";
    public const string PaymentResultRecorded = "client.payment.result-recorded";
    public const string RentalReservationWithdrawalRequested = "client.rental.reservation-withdraw-requested";

    // Admin -> Client
    public const string CategoryUpserted = "admin.catalog.category-upserted";
    public const string EquipmentUpserted = "admin.catalog.equipment-upserted";
    public const string CatalogSyncCompleted = "admin.catalog.sync-completed";
    public const string RentalOfferPrepared = "admin.rental.offer-prepared";
    public const string RentalInquiryRejected = "admin.rental.inquiry-rejected";
    public const string RentalBookingConfirmed = "admin.rental.booking-confirmed";
    public const string RentalBookingRejected = "admin.rental.booking-rejected";
    public const string RentalCancellationRejected = "admin.rental.cancel-rejected";
    public const string RentalReservationWithdrawalResolved = "admin.rental.reservation-withdraw-resolved";
    public const string BookingStatusChanged = "admin.rental.booking-status-changed";
    public const string RentalStatusChanged = "admin.rental.status-changed";
}
