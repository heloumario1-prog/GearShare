using System.Security.Cryptography;
using System.Text;
using GearShare.Client.Models;

namespace GearShare.Client.Services;

/// <summary>
/// Stable fingerprint of the customer-visible inquiry lifecycle.
/// No database writes or API-side effects; used only to detect a change.
/// </summary>
public static class InquiryLiveVersion
{
    public static string Calculate(
        RentalInquiry inquiry,
        RentalOffer? offer,
        RentalBooking? booking,
        RentalFulfillment? fulfillment,
        RentalCancellationRequest? cancellation,
        RentalPaymentAttempt? payment,
        DateTime? inquiryPublishedAtUtc,
        DateTime? cancellationPublishedAtUtc,
        DateTime? paymentPublishedAtUtc)
    {
        var values = new[]
        {
            inquiry.Status,
            inquiry.RejectionReason,
            inquiry.BookingRejectionReason,
            offer?.OfferId.ToString("N"),
            offer?.AcceptedAtUtc?.Ticks.ToString(),
            booking?.BookingId.ToString("N"),
            booking?.Status.ToString(),
            booking?.Revision.ToString(),
            booking?.ScheduledPickupAtUtc?.Ticks.ToString(),
            fulfillment?.Status.ToString(),
            fulfillment?.Revision.ToString(),
            cancellation?.RequestedAtUtc.Ticks.ToString(),
            cancellation?.RejectedAtUtc?.Ticks.ToString(),
            cancellation?.RejectionReason,
            payment?.PaymentAttemptId.ToString("N"),
            payment?.Outcome.ToString(),
            inquiryPublishedAtUtc?.Ticks.ToString(),
            cancellationPublishedAtUtc?.Ticks.ToString(),
            paymentPublishedAtUtc?.Ticks.ToString()
        };

        // Length-prefix elements so empty fields cannot create ambiguous joins.
        var serialized = new StringBuilder();
        foreach (var value in values)
        {
            var text = value ?? string.Empty;
            serialized.Append(text.Length).Append(':').Append(text);
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(serialized.ToString()));
        return Convert.ToHexString(hash);
    }
}
