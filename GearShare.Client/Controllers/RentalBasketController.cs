
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models;
using GearShare.Client.Services;
using GearShare.Client.Models.Messaging;
using GearShare.Client.ViewModels;
using GearShare.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Controllers;

[Authorize(Roles = CustomerRoles.Customer)]
public sealed class RentalBasketController(
    ApplicationDbContext db,
    UserManager<IdentityUser> userManager,
    ILogger<RentalBasketController> logger) : Controller
{
    private const int MaxQuantity = 100;
    private const int MaxDistinctItems = 20;

    [HttpGet]
    public async Task<IActionResult> Index(
        CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);

        if (customerId is null)
            return Challenge();

        var model = new RentalBasketPageViewModel
        {
            SubmissionToken = Guid.NewGuid()
        };

        await PopulateBasketAsync(
            model, customerId, cancellationToken);

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(
        Guid equipmentId,
        int quantity,
        CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);

        if (customerId is null)
            return Challenge();

        if (quantity < 1 || quantity > MaxQuantity)
        {
            TempData["BasketError"] =
                "Quantity must be between 1 and 100.";

            return RedirectToAction(nameof(Index));
        }

        var equipment = await db.Equipments
            .AsNoTracking()
            .Include(x => x.Category)
            .FirstOrDefaultAsync(
                x => x.Id == equipmentId,
                cancellationToken);

        if (equipment is null ||
            !equipment.IsActive ||
            !equipment.Category.IsActive)
        {
            TempData["BasketError"] =
                "This equipment is no longer available in the catalogue.";

            return RedirectToAction(nameof(Index));
        }

        var existing = await db.RentalBasketItems.FindAsync(
            new object[] { customerId, equipmentId },
            cancellationToken);

        if (existing is null)
        {
            int distinctCount = await db.RentalBasketItems
                .CountAsync(
                    x => x.CustomerId == customerId,
                    cancellationToken);

            if (distinctCount >= MaxDistinctItems)
            {
                TempData["BasketError"] =
                    "A basket can contain at most 20 different items.";

                return RedirectToAction(nameof(Index));
            }

            db.RentalBasketItems.Add(new RentalBasketItem
            {
                CustomerId = customerId,
                EquipmentId = equipmentId,
                Quantity = quantity
            });
        }
        else
        {
            if (existing.Quantity > MaxQuantity - quantity)
            {
                TempData["BasketError"] =
                    "The combined quantity exceeds 100.";

                return RedirectToAction(nameof(Index));
            }

            existing.Quantity += quantity;
        }

        await db.SaveChangesAsync(cancellationToken);

        TempData["BasketNotice"] =
            "Equipment added to your rental basket.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(
        Guid equipmentId,
        int quantity,
        CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);

        if (customerId is null)
            return Challenge();

        if (quantity < 1 || quantity > MaxQuantity)
        {
            TempData["BasketError"] =
                "Quantity must be between 1 and 100.";

            return RedirectToAction(nameof(Index));
        }

        var item = await db.RentalBasketItems.FindAsync(
            new object[] { customerId, equipmentId },
            cancellationToken);

        if (item is null)
            return NotFound();

        item.Quantity = quantity;

        await db.SaveChangesAsync(cancellationToken);

        TempData["BasketNotice"] = "Quantity updated.";

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(
        Guid equipmentId,
        CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);

        if (customerId is null)
            return Challenge();

        var item = await db.RentalBasketItems.FindAsync(
            new object[] { customerId, equipmentId },
            cancellationToken);

        if (item is not null)
        {
            db.RentalBasketItems.Remove(item);
            await db.SaveChangesAsync(cancellationToken);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(
        RentalBasketPageViewModel model,
        CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);

        if (customerId is null)
            return Challenge();

        if (model.SubmissionToken == Guid.Empty)
        {
            ModelState.AddModelError(
                string.Empty, "Invalid checkout submission.");
        }
        else
        {
            // Handle a repeated submission from the same form.
            var previous = await db.RentalInquiries
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.CustomerId == customerId &&
                         x.SubmissionToken == model.SubmissionToken,
                    cancellationToken);

            if (previous is not null)
            {
                return RedirectToAction(
                    nameof(Details),
                    new { id = previous.InquiryId });
            }
        }

        await PopulateBasketAsync(
            model, customerId, cancellationToken);

        if (model.Items.Count == 0)
        {
            ModelState.AddModelError(
                string.Empty,
                "Add equipment to your basket first.");
        }

        if (model.Items.Count > MaxDistinctItems)
        {
            ModelState.AddModelError(
                string.Empty,
                "Too many different equipment items.");
        }

        if (model.HasUnavailableItems)
        {
            ModelState.AddModelError(
                string.Empty,
                "Your basket contains inactive equipment. " +
                "Please remove it before submitting.");
        }

        if (string.IsNullOrWhiteSpace(model.CustomerName))
        {
            ModelState.AddModelError(
                nameof(model.CustomerName),
                "Please enter your full name.");
        }

        if (model.StartDate is DateOnly start &&
            model.EndDate is DateOnly end)
        {
            int days = end.DayNumber - start.DayNumber;

            if (start < DateOnly.FromDateTime(DateTime.UtcNow))
            {
                ModelState.AddModelError(
                    nameof(model.StartDate),
                    "The rental start date cannot be in the past.");
            }

            if (days < 1 || days > 90)
            {
                ModelState.AddModelError(
                    nameof(model.EndDate),
                    "Rental duration must be between 1 and 90 days.");
            }
        }

        if (string.IsNullOrWhiteSpace(model.CustomerEmail))
        {
            ModelState.AddModelError(
                string.Empty,
                "Your account must have an email address.");
        }

        if (!ModelState.IsValid)
        {
            return View("Index", model);
        }

        DateOnly startDate = model.StartDate!.Value;
        DateOnly endDate = model.EndDate!.Value;
        int rentalDays = endDate.DayNumber - startDate.DayNumber;

        decimal estimatedTotal = 0;
        var lines = new List<RentalInquiryLine>();

        foreach (var item in model.Items)
        {
            var equipment = item.Equipment;

            if (item.Quantity < 1 || item.Quantity > MaxQuantity ||
                equipment.DailyPrice <= 0 ||
                equipment.Currency != ContractRules.Currency)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "An equipment item has invalid quantity or pricing.");

                return View("Index", model);
            }

            decimal lineTotal;

            try
            {
                lineTotal = checked(
                    equipment.DailyPrice *
                    item.Quantity *
                    rentalDays);

                estimatedTotal = checked(
                    estimatedTotal + lineTotal);
            }
            catch (OverflowException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "The rental estimate exceeds the supported limit.");

                return View("Index", model);
            }

            if (estimatedTotal > 99999999.99m)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "The total rental estimate is too large.");

                return View("Index", model);
            }

            lines.Add(new RentalInquiryLine
            {
                EquipmentId = equipment.Id,
                EquipmentName = equipment.Name,
                EquipmentSku = equipment.Sku,
                Quantity = item.Quantity,
                EstimatedDailyRate = equipment.DailyPrice,
                EstimatedLineTotal = lineTotal
            });
        }

        Guid inquiryId = Guid.NewGuid();

        var payload = new RentalInquiryRequested(
            inquiryId,
            customerId,
            model.CustomerName.Trim(),
            model.CustomerEmail!,
            startDate,
            endDate,
            lines.Select(x => new RentalInquiryItem(
                x.EquipmentId,
                x.Quantity)).ToArray(),
            string.IsNullOrWhiteSpace(model.CustomerNotes)
                ? null
                : model.CustomerNotes.Trim(),
            string.IsNullOrWhiteSpace(model.CustomerPhone)
                ? null
                : model.CustomerPhone.Trim());

        var envelope = MessageEnvelopes.Create(
            MessageTypes.RentalInquiryRequested,
            payload,
            inquiryId);

        var inquiry = new RentalInquiry
        {
            InquiryId = inquiryId,
            SubmissionToken = model.SubmissionToken,
            CustomerId = customerId,
            CustomerName = payload.CustomerName,
            CustomerEmail = payload.CustomerEmail,
            CustomerPhone = payload.CustomerPhone,
            CustomerNotes = payload.CustomerNotes,
            StartDate = startDate,
            EndDate = endDate,
            EstimatedTotal = estimatedTotal,
            Currency = ContractRules.Currency,
            Status = "PendingOffer",
            OutboxMessageId = envelope.MessageId,
            SubmittedAtUtc = DateTime.UtcNow,
            Items = lines
        };

        var outbox = new OutboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            SchemaVersion = envelope.SchemaVersion,
            MessageType = envelope.MessageType,
            Exchange = RabbitMqTopology.EventsExchange,
            RoutingKey = RoutingKeys.RentalInquiryRequested,
            PayloadJson = JsonSerializer.Serialize(
                envelope,
                MessagingJson.CreateOptions()),
            OccurredAtUtc = envelope.OccurredAtUtc.UtcDateTime,
            CreatedAtUtc = DateTime.UtcNow
        };

        // Save the inquiry, Outbox event, and basket removal
        // within a single SQL Server transaction.
        await using var transaction =
            await db.Database.BeginTransactionAsync(
                cancellationToken);

        db.RentalInquiries.Add(inquiry);
        db.OutboxMessages.Add(outbox);
        db.RentalBasketItems.RemoveRange(model.Items);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Rental inquiry {InquiryId} submitted with {Count} items.",
            inquiryId,
            lines.Count);

        TempData["InquiryNotice"] =
            "Inquiry submitted. Your request is queued for Admin.";

        return RedirectToAction(
            nameof(Details),
            new { id = inquiryId });
    }

    [HttpGet]
    public async Task<IActionResult> History(
        CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);

        if (customerId is null)
            return Challenge();

        var inquiries = await db.RentalInquiries
            .AsNoTracking()
            .Include(x => x.Items)
            .Where(x => x.CustomerId == customerId)
            .OrderByDescending(x => x.SubmittedAtUtc)
            .ToListAsync(cancellationToken);

        // Expiration is derived from server time, not an inbox status change.
        // Keep the persisted "OfferReady" state unchanged; only its display
        // becomes expired when the offer deadline has passed.
        var readyIds = inquiries
            .Where(x => x.Status == "OfferReady")
            .Select(x => x.InquiryId)
            .ToArray();

        var expiredOfferIds = await db.RentalOffers
            .AsNoTracking()
            .Where(x => readyIds.Contains(x.InquiryId) &&
                        x.ExpiresAtUtc <= DateTime.UtcNow)
            .Select(x => x.InquiryId)
            .ToListAsync(cancellationToken);

        ViewData["ExpiredOfferIds"] = expiredOfferIds.ToHashSet();

        return View(inquiries);
    }

    // Pollable, customer-scoped version of the entire inquiry lifecycle.
    // RabbitMQ inbox handlers remain authoritative for Admin decisions.
    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> InquiryStatus(
        Guid id,
        CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);
        if (customerId is null)
            return Challenge();

        if (id == Guid.Empty)
            return NotFound();

        var inquiry = await db.RentalInquiries.AsNoTracking()
            .SingleOrDefaultAsync(x => x.InquiryId == id &&
                                       x.CustomerId == customerId,
                                  cancellationToken);
        if (inquiry is null)
            return NotFound();

        var offer = await db.RentalOffers.AsNoTracking()
            .FirstOrDefaultAsync(x => x.InquiryId == id, cancellationToken);

        var booking = await db.RentalBookings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.InquiryId == id, cancellationToken);

        var fulfillment = booking is null ? null :
            await db.RentalFulfillments.AsNoTracking()
                .FirstOrDefaultAsync(x => x.BookingId == booking.BookingId,
                                     cancellationToken);

        var cancellation = booking is null ? null :
            await db.RentalCancellationRequests.AsNoTracking()
                .FirstOrDefaultAsync(x => x.BookingId == booking.BookingId,
                                     cancellationToken);

        var payment = booking is null ? null :
            await db.RentalPaymentAttempts.AsNoTracking()
                .FirstOrDefaultAsync(x => x.BookingId == booking.BookingId,
                                     cancellationToken);

        var outboxIds = new[]
        {
            inquiry.OutboxMessageId,
            cancellation?.OutboxMessageId ?? Guid.Empty,
            payment?.OutboxMessageId ?? Guid.Empty
        }.Where(x => x != Guid.Empty).Distinct().ToArray();

        var published = await db.OutboxMessages.AsNoTracking()
            .Where(x => outboxIds.Contains(x.MessageId))
            .Select(x => new { x.MessageId, x.PublishedAtUtc })
            .ToListAsync(cancellationToken);

        DateTime? Published(Guid messageId) =>
            published.FirstOrDefault(x => x.MessageId == messageId)
                ?.PublishedAtUtc;

        string version = InquiryLiveVersion.Calculate(
            inquiry, offer, booking, fulfillment, cancellation, payment,
            Published(inquiry.OutboxMessageId),
            cancellation is null ? null : Published(cancellation.OutboxMessageId),
            payment is null ? null : Published(payment.OutboxMessageId));

        // Expiration can change on the server clock without a RabbitMQ event.
        bool offerExpired = inquiry.Status == "OfferReady" &&
                            offer is not null &&
                            offer.ExpiresAtUtc <= DateTime.UtcNow;

        return Json(new { version, offerExpired });
    }

    // A single request handles every inquiry on the history page.
    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> HistoryStatus(
        CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);
        if (customerId is null)
            return Challenge();

        DateTime nowUtc = DateTime.UtcNow;

        var inquiries = await db.RentalInquiries.AsNoTracking()
            .Where(x => x.CustomerId == customerId)
            .OrderBy(x => x.InquiryId)
            .Select(x => new
            {
                id = x.InquiryId,
                status = x.Status == "OfferReady" &&
                    db.RentalOffers.Any(o =>
                        o.InquiryId == x.InquiryId &&
                        o.ExpiresAtUtc <= nowUtc)
                    ? "Expired"
                    : x.Status
            })
            .ToListAsync(cancellationToken);

        return Json(new { inquiries });
    }

    [HttpGet]
    public async Task<IActionResult> Details(
        Guid id,
        CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);

        if (customerId is null)
            return Challenge();

        var inquiry = await db.RentalInquiries
            .AsNoTracking()
            .Include(x => x.Items)
            .FirstOrDefaultAsync(
                x => x.InquiryId == id &&
                     x.CustomerId == customerId,
                cancellationToken);

        if (inquiry is null)
            return NotFound();

        DateTime? publishedAtUtc = await db.OutboxMessages
            .AsNoTracking()
            .Where(x => x.MessageId == inquiry.OutboxMessageId)
            .Select(x => x.PublishedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        ViewData["PublishedAtUtc"] = publishedAtUtc;

        var offer = await db.RentalOffers
            .AsNoTracking()
            .Include(x => x.OfferedItems)
            .Include(x => x.MissingItems)
            .AsSplitQuery()
            .FirstOrDefaultAsync(
                x => x.InquiryId == inquiry.InquiryId,
                cancellationToken);

        ViewData["Offer"] = offer;

        var booking = await db.RentalBookings
            .AsNoTracking()
            .Include(x => x.Inquiry)
            .Include(x => x.Items)
            .FirstOrDefaultAsync(
                x => x.InquiryId == inquiry.InquiryId,
                cancellationToken);

        ViewData["Booking"] = booking;

        if (booking is not null)
        {
            ViewData["RentalFulfillment"] =
                await db.RentalFulfillments
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        x => x.BookingId == booking.BookingId,
                        cancellationToken);

            ViewData["RentalFulfillmentHistory"] =
                await db.RentalFulfillmentHistory
                    .AsNoTracking()
                    .Where(x => x.BookingId == booking.BookingId)
                    .OrderBy(x => x.Revision)
                    .ToListAsync(cancellationToken);
        }

        if (booking is not null)
        {
            var cancellationRequest =
                await db.RentalCancellationRequests
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.BookingId == booking.BookingId,
                        cancellationToken);

            ViewData["CancellationRequest"] =
                cancellationRequest;

            if (cancellationRequest is not null)
            {
                ViewData["CancellationPublishedAtUtc"] =
                    await db.OutboxMessages
                        .AsNoTracking()
                        .Where(x =>
                            x.MessageId ==
                            cancellationRequest.OutboxMessageId)
                        .Select(x => x.PublishedAtUtc)
                        .FirstOrDefaultAsync(cancellationToken);
            }
        }


        if (booking is not null)
        {
            var paymentAttempt = await db.RentalPaymentAttempts
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.BookingId == booking.BookingId,
                    cancellationToken);

            ViewData["PaymentAttempt"] = paymentAttempt;

            if (paymentAttempt is not null)
            {
                DateTime? paymentPublishedAtUtc = await db.OutboxMessages
                    .AsNoTracking()
                    .Where(x =>
                        x.MessageId == paymentAttempt.OutboxMessageId)
                    .Select(x => x.PublishedAtUtc)
                    .FirstOrDefaultAsync(cancellationToken);

                ViewData["PaymentMessagePublishedAtUtc"] =
                    paymentPublishedAtUtc;

            }
        }


        return View(inquiry);
    }

    private async Task PopulateBasketAsync(
        RentalBasketPageViewModel model,
        string customerId,
        CancellationToken cancellationToken)
    {
        model.Items = await db.RentalBasketItems
            .Include(x => x.Equipment)
                .ThenInclude(x => x.Category)
            .Where(x => x.CustomerId == customerId)
            .OrderBy(x => x.Equipment.Name)
            .ToListAsync(cancellationToken);

        var account = await userManager.FindByIdAsync(customerId);

        // Do not trust a posted email value.
        model.CustomerEmail = account?.Email;
    }
}