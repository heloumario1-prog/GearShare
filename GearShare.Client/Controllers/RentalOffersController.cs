
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models.Messaging;
using GearShare.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Controllers;

[Authorize(Roles = CustomerRoles.Customer)]
public sealed class RentalOffersController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager,
    ILogger<RentalOffersController> logger) : Controller
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Accept(
        Guid inquiryId,
        Guid offerId,
        CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);

        if (customerId is null)
            return Challenge();

        if (inquiryId == Guid.Empty || offerId == Guid.Empty)
            return BadRequest();

        var inquiry = await db.RentalInquiries
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.InquiryId == inquiryId &&
                     x.CustomerId == customerId,
                cancellationToken);

        if (inquiry is null)
            return NotFound();

        var offer = await db.RentalOffers
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.OfferId == offerId &&
                     x.InquiryId == inquiryId,
                cancellationToken);

        if (offer is null)
            return NotFound();

        DateTimeOffset now = DateTimeOffset.UtcNow;

        if (offer.ExpiresAtUtc <= now.UtcDateTime)
        {
            TempData["OfferError"] =
                "This offer has expired. Please submit a new inquiry.";

            return RedirectToAction(
                "Details", "RentalBasket",
                new { id = inquiryId });
        }

        await using var transaction =
            await db.Database.BeginTransactionAsync(
                cancellationToken);

        // Atomic state transition: only one acceptance wins.
        int changed = await db.RentalInquiries
            .Where(x =>
                x.InquiryId == inquiryId &&
                x.CustomerId == customerId &&
                x.Status == "OfferReady" &&
                db.RentalOffers.Any(o =>
                    o.OfferId == offerId &&
                    o.InquiryId == x.InquiryId &&
                    o.ExpiresAtUtc > now.UtcDateTime))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    x => x.Status,
                    "OfferAcceptancePending"),
                cancellationToken);

        if (changed != 1)
        {
            TempData["OfferError"] =
                "The offer is no longer available for acceptance.";

            return RedirectToAction(
                "Details", "RentalBasket",
                new { id = inquiryId });
        }

        await db.RentalOffers
            .Where(x => x.OfferId == offerId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    x => x.AcceptedAtUtc,
                    (DateTime?)now.UtcDateTime),
                cancellationToken);

        var payload = new RentalOfferAccepted(
            inquiryId,
            offerId,
            now);

        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalOfferAccepted,
            payload,
            inquiryId);

        db.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            SchemaVersion = envelope.SchemaVersion,
            MessageType = envelope.MessageType,
            Exchange = RabbitMqTopology.EventsExchange,
            RoutingKey = RoutingKeys.RentalOfferAccepted,
            PayloadJson = JsonSerializer.Serialize(
                envelope,
                MessagingJson.CreateOptions()),
            OccurredAtUtc = envelope.OccurredAtUtc.UtcDateTime,
            CreatedAtUtc = DateTime.UtcNow
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Customer accepted offer {OfferId} for inquiry {InquiryId}.",
            offerId,
            inquiryId);

        TempData["InquiryNotice"] =
            "Offer acceptance queued. Waiting for Admin " +
            "to confirm availability and create the booking.";

        return RedirectToAction(
            "Details", "RentalBasket",
            new { id = inquiryId });
    }

    // An unaccepted offer does not reserve stock or create an Admin
    // reservation. Declining it is an atomic Client-only state change.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Decline(
        Guid inquiryId,
        Guid offerId,
        CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);
        if (customerId is null)
            return Challenge();
        if (inquiryId == Guid.Empty || offerId == Guid.Empty)
            return BadRequest();

        DateTime nowUtc = DateTime.UtcNow;

        int changed = await db.RentalInquiries
            .Where(x =>
                x.InquiryId == inquiryId &&
                x.CustomerId == customerId &&
                x.Status == "OfferReady" &&
                db.RentalOffers.Any(o =>
                    o.InquiryId == inquiryId &&
                    o.OfferId == offerId &&
                    o.ExpiresAtUtc > nowUtc))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    x => x.Status, "OfferDeclined"),
                cancellationToken);

        TempData[changed == 1 ? "InquiryNotice" : "OfferError"] =
            changed == 1
                ? "Offer declined. You may submit a new inquiry."
                : "This offer is expired or is no longer available to decline.";

        return RedirectToAction(
            "Details", "RentalBasket", new { id = inquiryId });
    }

    // After accepting an offer but before Admin approval, request an
    // authoritative withdrawal. Client does not assume it succeeded.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Withdraw(
        Guid inquiryId,
        Guid offerId,
        CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);
        if (customerId is null)
            return Challenge();
        if (inquiryId == Guid.Empty || offerId == Guid.Empty)
            return BadRequest();

        await using var transaction =
            await db.Database.BeginTransactionAsync(cancellationToken);

        int changed = await db.RentalInquiries
            .Where(x =>
                x.InquiryId == inquiryId &&
                x.CustomerId == customerId &&
                x.Status == "OfferAcceptancePending" &&
                db.RentalOffers.Any(o =>
                    o.OfferId == offerId &&
                    o.InquiryId == inquiryId &&
                    o.AcceptedAtUtc != null))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    x => x.Status, "WithdrawalPending"),
                cancellationToken);

        if (changed != 1)
        {
            TempData["OfferError"] =
                "This request is no longer awaiting Admin approval.";
            return RedirectToAction(
                "Details", "RentalBasket", new { id = inquiryId });
        }

        var payload = new RentalReservationWithdrawalRequested(
            inquiryId, offerId);
        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalReservationWithdrawalRequested,
            payload, inquiryId);

        db.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            SchemaVersion = envelope.SchemaVersion,
            MessageType = envelope.MessageType,
            Exchange = RabbitMqTopology.EventsExchange,
            RoutingKey = RoutingKeys.RentalReservationWithdrawalRequested,
            PayloadJson = JsonSerializer.Serialize(
                envelope, MessagingJson.CreateOptions()),
            OccurredAtUtc = envelope.OccurredAtUtc.UtcDateTime,
            CreatedAtUtc = envelope.OccurredAtUtc.UtcDateTime
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Customer requested withdrawal for offer {OfferId}.",
            offerId);

        TempData["InquiryNotice"] =
            "Withdrawal requested. Awaiting Admin confirmation.";
        return RedirectToAction(
            "Details", "RentalBasket", new { id = inquiryId });
    }
}
