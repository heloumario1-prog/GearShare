namespace GearShare.Client.Services;

/// <summary>
/// Customer-facing wording for stored inquiry status codes. Display only:
/// the stored values and lifecycle rules are unchanged.
/// </summary>
public static class InquiryStatusText
{
    public static string Label(string? status) => status switch
    {
        "PendingOffer" => "Waiting for offer",
        "OfferReady" => "Offer ready",
        "Expired" => "Offer expired",
        "OfferAcceptancePending" => "Awaiting approval",
        "WithdrawalPending" => "Withdrawal pending",
        "Withdrawn" => "Withdrawn",
        "OfferDeclined" => "Offer declined",
        "Rejected" => "Not available",
        "BookingConfirmed" => "Booking confirmed",
        "BookingPaid" => "Paid",
        "BookingRejected" => "Booking rejected",
        "BookingCancelled" => "Booking cancelled",
        null or "" => "Unknown",
        _ => status
    };

    public static string Booking(GearShare.Contracts.BookingStatus status) => status switch
    {
        GearShare.Contracts.BookingStatus.AwaitingPayment => "Awaiting payment",
        GearShare.Contracts.BookingStatus.Paid => "Paid",
        GearShare.Contracts.BookingStatus.Cancelled => "Cancelled",
        GearShare.Contracts.BookingStatus.Expired => "Expired (not paid in time)",
        _ => status.ToString()
    };
}
