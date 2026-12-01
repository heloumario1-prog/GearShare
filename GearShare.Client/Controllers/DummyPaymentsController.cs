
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

[Authorize(Roles = CustomerRoles.Customer)]
public sealed class DummyPaymentsController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager,
    IWebHostEnvironment environment,
    ILogger<DummyPaymentsController> logger) : Controller
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(
        Guid bookingId,
        string outcome,
        CancellationToken cancellationToken)
    {
        // Never expose simulated payments in production.
        if (environment.EnvironmentName != "Development")
            return NotFound();

        if (bookingId == Guid.Empty)
            return BadRequest();

        PaymentOutcome paymentOutcome;

        if (outcome == "Succeeded")
        {
            paymentOutcome = PaymentOutcome.Succeeded;
        }
        else if (outcome == "Failed")
        {
            paymentOutcome = PaymentOutcome.Failed;
        }
        else
        {
            return BadRequest("Invalid simulated payment outcome.");
        }

        string? customerId = userManager.GetUserId(User);

        if (customerId is null)
            return Challenge();

        await using var transaction =
            await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

        var booking = await db.RentalBookings
            .Include(x => x.Inquiry)
            .FirstOrDefaultAsync(
                x => x.BookingId == bookingId &&
                     x.Inquiry.CustomerId == customerId,
                cancellationToken);

        if (booking is null)
            return NotFound();

        IActionResult BackToBooking() => RedirectToAction(
            "Details",
            "RentalBasket",
            new { id = booking.InquiryId });

        if (booking.Status != BookingStatus.AwaitingPayment)
        {
            TempData["PaymentError"] =
                "This booking is no longer awaiting payment.";

            return BackToBooking();
        }

        DateTime now = DateTime.UtcNow;

        if (booking.PaymentDueAtUtc <= now)
        {
            TempData["PaymentError"] =
                "The payment deadline has passed. " +
                "Await Admin's authoritative status.";

            return BackToBooking();
        }

        bool alreadySubmitted = await db.RentalPaymentAttempts
            .AnyAsync(
                x => x.BookingId == booking.BookingId,
                cancellationToken);

        if (alreadySubmitted)
        {
            TempData["PaymentNotice"] =
                "A simulated payment result was already submitted " +
                "for this booking.";

            return BackToBooking();
        }

        Guid attemptId = Guid.NewGuid();

        var payload = new PaymentResultRecorded(
            booking.BookingId,
            attemptId,
            paymentOutcome,
            booking.Total,
            booking.Currency,
            $"SIMULATED-NO-CHARGE-{attemptId:N}");

        var envelope = MessageEnvelopes.Create(
            MessageTypes.PaymentResultRecorded,
            payload,
            booking.InquiryId);

        var attempt = new RentalPaymentAttempt
        {
            PaymentAttemptId = attemptId,
            BookingId = booking.BookingId,
            OutboxMessageId = envelope.MessageId,
            Outcome = paymentOutcome,
            Amount = booking.Total,
            Currency = booking.Currency,
            CreatedAtUtc = now
        };

        var outbox = new OutboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            SchemaVersion = envelope.SchemaVersion,
            MessageType = envelope.MessageType,
            Exchange = RabbitMqTopology.EventsExchange,
            RoutingKey = RoutingKeys.PaymentResultRecorded,
            PayloadJson = JsonSerializer.Serialize(
                envelope,
                MessagingJson.CreateOptions()),
            OccurredAtUtc = envelope.OccurredAtUtc.UtcDateTime,
            CreatedAtUtc = now
        };

        // One transaction saves both the attempt and event.
        db.RentalPaymentAttempts.Add(attempt);
        db.OutboxMessages.Add(outbox);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Dummy payment attempt {AttemptId}: {Outcome} " +
            "for booking {BookingId}.",
            attemptId,
            paymentOutcome,
            booking.BookingId);

        TempData["PaymentNotice"] =
            "Simulated payment outcome queued for Admin. " +
            "No real payment occurred. The booking remains " +
            "AwaitingPayment until Admin sends its decision.";

        return BackToBooking();
    }
}
