
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models.Messaging;
using GearShare.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Controllers;

[Authorize]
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
}