
using System.Data;
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models;
using GearShare.Client.Models.Messaging;
using GearShare.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Controllers;

[Authorize]
public sealed class RentalCancellationsController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager,
    ILogger<RentalCancellationsController> logger)
    : Controller
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestCancellation(
        Guid bookingId,
        string? reason,
        CancellationToken ct)
    {
        if (bookingId == Guid.Empty)
            return BadRequest();

        string? customerId = userManager.GetUserId(User);

        if (customerId is null)
            return Challenge();

        reason = string.IsNullOrWhiteSpace(reason)
            ? null
            : reason.Trim();

        if (reason?.Length > 500)
            return BadRequest(
                "Cancellation reason cannot exceed 500 characters.");

        await using var transaction =
            await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, ct);

        var booking = await db.RentalBookings
            .Include(x => x.Inquiry)
            .SingleOrDefaultAsync(
                x => x.BookingId == bookingId &&
                     x.Inquiry.CustomerId == customerId,
                ct);

        if (booking is null)
            return NotFound();

        IActionResult Back() => RedirectToAction(
            "Details",
            "RentalBasket",
            new { id = booking.InquiryId });

        if (booking.Status is not
                (BookingStatus.AwaitingPayment or BookingStatus.Paid))
        {
            TempData["CancellationError"] =
                "This booking is not eligible for cancellation.";

            return Back();
        }

        bool alreadyRequested =
            await db.RentalCancellationRequests.AnyAsync(
                x => x.BookingId == bookingId, ct);

        if (alreadyRequested)
        {
            TempData["CancellationNotice"] =
                "A cancellation request has already been submitted.";

            return Back();
        }

        var payload = new RentalCancellationRequested(
            booking.BookingId,
            reason);

        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalCancellationRequested,
            payload,
            booking.InquiryId);

        DateTime now = DateTime.UtcNow;

        db.RentalCancellationRequests.Add(
            new RentalCancellationRequest
            {
                BookingId = booking.BookingId,
                OutboxMessageId = envelope.MessageId,
                Reason = reason,
                RequestedAtUtc = now
            });

        db.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            SchemaVersion = envelope.SchemaVersion,
            MessageType = envelope.MessageType,
            Exchange = RabbitMqTopology.EventsExchange,
            RoutingKey = RoutingKeys.RentalCancellationRequested,
            PayloadJson = JsonSerializer.Serialize(
                envelope,
                MessagingJson.CreateOptions()),
            OccurredAtUtc = envelope.OccurredAtUtc.UtcDateTime,
            CreatedAtUtc = now
        });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        logger.LogInformation(
            "Cancellation request queued for booking {BookingId}.",
            bookingId);

        TempData["CancellationNotice"] =
            "Your cancellation request was submitted. " +
            "Waiting for Admin's decision.";

        return Back();
    }
}
