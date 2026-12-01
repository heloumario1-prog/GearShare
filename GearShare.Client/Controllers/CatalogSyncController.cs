
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models.Messaging;
using GearShare.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;

namespace GearShare.Client.Controllers;

[Authorize(Roles = CustomerRoles.Customer)]
public sealed class CatalogSyncController(
    ApplicationDbContext context,
    IWebHostEnvironment environment,
    ILogger<CatalogSyncController> logger
) : Controller
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ActionName("Request")]
    public async Task<IActionResult> RequestSync(
    CancellationToken cancellationToken)
    {
        // Temporary development-only trigger.
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        // Unique identifier for this catalogue sync batch.
        Guid syncRequestId = Guid.NewGuid();

        var payload = new CatalogSyncRequested(
            syncRequestId);

        // The shared contract creates the wire envelope.
        var envelope = MessageEnvelopes.Create(
            MessageTypes.CatalogSyncRequested,
            payload,
            syncRequestId);

        // Persist the complete envelope in the Outbox.
        var outboxMessage = new OutboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            SchemaVersion = envelope.SchemaVersion,
            MessageType = envelope.MessageType,

            Exchange = RabbitMqTopology.EventsExchange,
            RoutingKey = RoutingKeys.CatalogSyncRequested,

            PayloadJson = JsonSerializer.Serialize(
                envelope,
                MessagingJson.CreateOptions()),

            OccurredAtUtc = envelope.OccurredAtUtc.UtcDateTime,
            CreatedAtUtc = DateTime.UtcNow
        };

        context.OutboxMessages.Add(outboxMessage);

        await context.SaveChangesAsync(
            cancellationToken);

        logger.LogInformation(
            "Catalogue sync request {SyncRequestId} queued " +
            "with MessageId {MessageId}.",
            syncRequestId,
            envelope.MessageId);

        TempData["CatalogSyncNotice"] =
            "Catalogue synchronization requested. " +
            "The event has been saved to the Outbox.";

        return RedirectToAction("Index", "Catalog");
    }
}
