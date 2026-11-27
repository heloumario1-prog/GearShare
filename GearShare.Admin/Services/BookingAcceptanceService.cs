using System.Text.Json;
using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Admin.Services.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Services;

public sealed class BookingAcceptanceService(
    ApplicationDbContext context,
    CatalogueEventService eventService)
{
    public async Task ProcessAsync(
        MessageEnvelope<RentalOfferAccepted> envelope,
        CancellationToken cancellationToken = default)
    {
        var acceptance = envelope.Payload;

        if (acceptance.OfferId == Guid.Empty ||
            acceptance.InquiryId == Guid.Empty)
        {
            throw new ArgumentException(
                "Invalid offer acceptance.");
        }

        var existingReservation = await context.Reservations
            .AnyAsync(
                r => r.AcceptedOfferId == acceptance.OfferId,
                cancellationToken);

        if (existingReservation)
        {
            return;
        }

        var storedOffer = await context.RentalOffers
            .FirstOrDefaultAsync(
                o => o.Id == acceptance.OfferId,
                cancellationToken);

        if (storedOffer == null ||
            storedOffer.InquiryId != acceptance.InquiryId)
        {
            Reject(envelope, "The rental offer was not found.");
            return;
        }

        // A withdrawal may be delivered before a queued offer acceptance.
        // Never recreate a reservation for a withdrawn offer.
        if (storedOffer.WithdrawnAtUtc.HasValue)
            return;

        if (DateTimeOffset.UtcNow >= storedOffer.ExpiresAtUtc)
        {
            Reject(envelope, "The rental offer has expired.");
            return;
        }

        var options = MessagingJson.CreateOptions();

        var inquiry =
            JsonSerializer.Deserialize<RentalInquiryRequested>(
                storedOffer.InquiryJson, options);

        var offer =
            JsonSerializer.Deserialize<RentalOfferPrepared>(
                storedOffer.OfferJson, options);

        if (inquiry == null || offer == null ||
            inquiry.InquiryId != acceptance.InquiryId ||
            offer.InquiryId != acceptance.InquiryId ||
            offer.OfferId != acceptance.OfferId ||
            offer.OfferedItems.Count == 0)
        {
            Reject(envelope, "The stored rental offer is invalid.");
            return;
        }

        var reservation = new Reservation
        {
            Id = Guid.NewGuid(),
            AcceptedOfferId = storedOffer.Id,
            CustomerId = inquiry.CustomerId,
            CustomerName = inquiry.CustomerName,
            CustomerEmail = inquiry.CustomerEmail,
            CustomerNotes = inquiry.CustomerNotes,
            StartDate = offer.StartDate,
            EndDate = offer.EndDate,
            Currency = offer.Currency,
            Status = ReservationStatus.Requested,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        foreach (var line in offer.OfferedItems)
        {
            var equipment = await context.Equipment
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    e => e.Id == line.EquipmentId,
                    cancellationToken);

            if (equipment == null)
            {
                Reject(
                    envelope,
                    "One or more equipment items no longer exist.");

                return;
            }

            reservation.Items.Add(new ReservationItem
            {
                Id = Guid.NewGuid(),
                ReservationId = reservation.Id,
                EquipmentId = equipment.Id,
                EquipmentName = equipment.Name,
                EquipmentSKU = equipment.SKU,
                Quantity = line.OfferedQuantity,
                ApprovedDailyPrice = line.DailyRate
            });
        }

        context.Reservations.Add(reservation);
    }

    private void Reject(
        MessageEnvelope<RentalOfferAccepted> envelope,
        string reason)
    {
        var rejection = new RentalBookingRejected(
            envelope.Payload.InquiryId,
            envelope.Payload.OfferId,
            reason);

        eventService.QueueMessage(
            MessageTypes.RentalBookingRejected,
            RoutingKeys.RentalBookingRejected,
            rejection,
            envelope.CorrelationId);
    }
}