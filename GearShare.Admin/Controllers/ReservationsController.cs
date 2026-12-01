using System.Data;
using System.Security.Claims;
using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Admin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using GearShare.Admin.Services.Messaging;
using GearShare.Contracts;

namespace GearShare.Admin.Controllers
{
    [Authorize(Roles = "Admin,Staff,Manager")]
    public class ReservationsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly EquipmentAvailabilityService _availability;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<ReservationsController> _logger;
        private readonly CatalogueEventService _eventService;
        public ReservationsController(
            ApplicationDbContext context,
            EquipmentAvailabilityService availability,
            IWebHostEnvironment environment,
            ILogger<ReservationsController> logger,
            CatalogueEventService eventService)
        {
            _context = context;
            _availability = availability;
            _environment = environment;
            _logger = logger;
            _eventService = eventService;
        }

        public async Task<IActionResult> Index(
            string? search,
            ReservationStatus? status)
        {
            var query = _context.Reservations
                .AsNoTracking()
                .Include(r => r.Items)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();

                query = query.Where(r =>
                    r.CustomerName.Contains(search) ||
                    r.CustomerEmail.Contains(search) ||
                    r.Items.Any(item =>
                        item.EquipmentName.Contains(search) ||
                        item.EquipmentSKU.Contains(search)));
            }

            if (status.HasValue &&
                Enum.IsDefined(typeof(ReservationStatus), status.Value))
            {
                query = query.Where(r => r.Status == status.Value);
            }
            else
            {
                status = null;
            }

            ViewData["Search"] = search;
            ViewData["SelectedStatus"] = status?.ToString();
            ViewData["CanCreateTest"] =
                _environment.IsDevelopment() &&
                User.IsInRole("Admin");

            return View(await query
                .OrderByDescending(r => r.CreatedAtUtc)
                .ThenBy(r => r.Id)
                .ToListAsync());
        }

        public async Task<IActionResult> Details(Guid id)
        {
            if (User.IsInRole("Admin"))
            {
                ViewBag.ReconciliationPayments = await _context.BookingPaymentRecords
                    .AsNoTracking()
                    .Where(p => p.BookingId == id && p.RequiresReconciliation)
                    .OrderBy(p => p.RecordedAtUtc)
                    .ToListAsync();
            }

            var reservation = await _context.Reservations
                .AsNoTracking()
                .Include(r => r.Items)
                    .ThenInclude(item => item.Equipment)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
            {
                return NotFound();
            }

            return View(reservation);
        }

        // Development-only substitute for incoming Client requests.
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CreateTest()
        {
            if (!_environment.IsDevelopment())
            {
                return NotFound();
            }

            var tomorrow = DateOnly.FromDateTime(
                DateTime.Today.AddDays(1));

            await LoadEquipmentOptionsAsync();

            return View(new CreateTestReservationViewModel
            {
                StartDate = tomorrow,
                EndDate = tomorrow.AddDays(1)
            });
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateTest(
            CreateTestReservationViewModel model)
        {
            if (!_environment.IsDevelopment())
            {
                return NotFound();
            }

            model.CustomerName =
                (model.CustomerName ?? string.Empty).Trim();

            model.CustomerEmail =
                (model.CustomerEmail ?? string.Empty).Trim();

            model.CustomerNotes = model.CustomerNotes?.Trim();

            if (string.IsNullOrWhiteSpace(model.CustomerName))
            {
                ModelState.AddModelError(
                    nameof(model.CustomerName),
                    "Enter a customer name.");
            }

            if (ModelState.IsValid)
            {
                var equipment = await _context.Equipment
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e =>
                        e.Id == model.EquipmentId &&
                        e.IsActive &&
                        e.Category != null &&
                        e.Category.IsActive);

                if (equipment == null)
                {
                    ModelState.AddModelError(
                        nameof(model.EquipmentId),
                        "Select active equipment in an active category.");
                }
                else
                {
                    // Requests do not reserve stock.
                    // Availability is checked when approving.
                    var reservation = new Reservation
                    {
                        Id = Guid.NewGuid(),
                        CustomerId = $"local-test:{Guid.NewGuid():N}",
                        CustomerName = model.CustomerName,
                        CustomerEmail = model.CustomerEmail,
                        StartDate = model.StartDate,
                        EndDate = model.EndDate,
                        CustomerNotes = model.CustomerNotes,
                        Currency = "USD",
                        Status = ReservationStatus.Requested,
                        CreatedAtUtc = DateTimeOffset.UtcNow,
                        Items = new List<ReservationItem>
                        {
                            new ReservationItem
                            {
                                Id = Guid.NewGuid(),
                                EquipmentId = equipment.Id,
                                EquipmentName = equipment.Name,
                                EquipmentSKU = equipment.SKU,
                                Quantity = model.Quantity
                            }
                        }
                    };

                    _context.Reservations.Add(reservation);

                    try
                    {
                        await _context.SaveChangesAsync();

                        TempData["Success"] =
                            "Local test request created. Review it below.";

                        return RedirectToAction(
                            nameof(Details),
                            new { id = reservation.Id });
                    }
                    catch (DbUpdateException ex)
                    {
                        _logger.LogError(
                            ex,
                            "Could not create a local test reservation.");

                        ModelState.AddModelError(
                            string.Empty,
                            "The request could not be saved. " +
                            "Reload the page and try again.");
                    }
                }
            }

            await LoadEquipmentOptionsAsync(model.EquipmentId);

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Approve(
    Guid id,
    string? rowVersion,
    DateTime? scheduledPickup = null)
        {
            return ChangeStatusAsync(
                id,
                rowVersion,
                ReservationStatus.Approved,
                null,
                scheduledPickup);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Reject(
            Guid id,
            string? rowVersion,
            string? reason)
        {
            return ChangeStatusAsync(
                id,
                rowVersion,
                ReservationStatus.Rejected,
                reason);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Cancel(
            Guid id,
            string? rowVersion,
            string? reason)
        {
            return ChangeStatusAsync(
                id,
                rowVersion,
                ReservationStatus.Cancelled,
                reason);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DecideCancellation(Guid id, string? rowVersion, bool approve, string? reason)
        {
            byte[] version;
            try { version = Convert.FromBase64String(rowVersion ?? ""); }
            catch (FormatException) { return BadRequest("Invalid reservation version."); }
            var reviewer = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(reviewer)) return Forbid();
            reason = reason?.Trim();
            if (reason?.Length > 1000 || (!approve && string.IsNullOrWhiteSpace(reason)))
                return DecisionError(id, "Enter a valid decision reason (maximum 1000 characters).");
            try
            {
                await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                var booking = await _context.Reservations.SingleOrDefaultAsync(r => r.Id == id);
                if (booking == null) return NotFound();
                if (!booking.RowVersion.SequenceEqual(version) || !booking.CancellationRequestedAtUtc.HasValue ||
                    booking.CancellationDecidedAtUtc.HasValue || !booking.CancellationCorrelationId.HasValue)
                    return DecisionError(id, "No current cancellation request. Reload the page.");
                var service = new BookingCancellationService(_context, _eventService);
                var error = await service.EligibilityErrorAsync(booking, booking.CancellationRequestedAtUtc.Value);
                var accepted = approve && error == null;
                var decision = accepted ? (reason ?? "Customer cancellation approved.") : (error ?? reason ?? "Cancellation rejected.");
                booking.CancellationDecidedAtUtc = DateTimeOffset.UtcNow;
                booking.CancellationDecisionReason = decision;
                booking.CancellationReviewedByUserId = reviewer;
                if (accepted)
                {
                    booking.Status = ReservationStatus.Cancelled;
                    booking.BookingStatus = BookingStatus.Cancelled;
                    booking.CancelledAtUtc = DateTimeOffset.UtcNow;
                    booking.BookingRevision++;
                    _eventService.QueueMessage(MessageTypes.BookingStatusChanged, RoutingKeys.BookingStatusChanged,
                        new BookingStatusChanged(id, BookingStatus.Cancelled, booking.BookingRevision, decision),
                        booking.CancellationCorrelationId.Value);
                }
                else service.Reject(id, booking.CancellationCorrelationId.Value, decision);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                TempData[accepted ? "Success" : "Error"] = decision;
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (Exception ex) when (ex is DbUpdateException || SqlServerErrors.IsDeadlock(ex))
            {
                _logger.LogWarning(ex, "Cancellation decision failed for {BookingId}", id);
                return DecisionError(id, "Concurrent update or database error. Reload and retry.");
            }
        }

        private async Task<IActionResult> ChangeStatusAsync(
            Guid id,
            string? rowVersion,
            ReservationStatus targetStatus,
            string? reason,
            DateTime? scheduledPickup = null)
        {
            byte[] submittedVersion;

            try
            {
                submittedVersion =
                    Convert.FromBase64String(rowVersion ?? string.Empty);
            }
            catch (FormatException)
            {
                return BadRequest("Invalid reservation version.");
            }

            if (submittedVersion.Length == 0)
            {
                return BadRequest("The reservation version is required.");
            }

            var reviewerId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrWhiteSpace(reviewerId))
            {
                return Forbid();
            }

            reason = reason?.Trim();

            if (targetStatus != ReservationStatus.Approved &&
                (string.IsNullOrWhiteSpace(reason) ||
                 reason.Length > 1000))
            {
                return DecisionError(
                    id,
                    "Enter a reason between 1 and 1000 characters.");
            }

            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable);

                var reservation = await _context.Reservations
                    .Include(r => r.AcceptedOffer)
                    .Include(r => r.Items)
                    .ThenInclude(item => item.Equipment)
                    .FirstOrDefaultAsync(r => r.Id == id);

                if (reservation == null)
                {
                    return NotFound();
                }

                if (!reservation.RowVersion.SequenceEqual(
                        submittedVersion))
                {
                    return DecisionError(
                        id,
                        "This reservation changed after you opened it. " +
                        "Review the latest details and try again.");
                }

                var lebanonTimeZone =
                    TimeZoneInfo.FindSystemTimeZoneById("Asia/Beirut");

                var lebanonNow = TimeZoneInfo.ConvertTime(
                    DateTimeOffset.UtcNow,
                    lebanonTimeZone);

                var today = DateOnly.FromDateTime(
                    lebanonNow.DateTime);
                if (targetStatus == ReservationStatus.Cancelled)
                {
                    if (reservation.BookingStatus.HasValue)
                    {
                        return DecisionError(
                            id,
                            "Confirmed customer bookings require synchronized cancellation.");
                    }
                    if (reservation.Status != ReservationStatus.Requested &&
                        reservation.Status != ReservationStatus.Approved)
                    {
                        return DecisionError(
                            id,
                            "Only requested or approved reservations can be cancelled.");
                    }

                    // Once a rental has started, its handling will belong
                    // to the pickup/return workflow.
                    if (reservation.Status == ReservationStatus.Approved &&
                        reservation.StartDate <= today)
                    {
                        return DecisionError(
                            id,
                            "Approved reservations can only be cancelled " +
                            "before their start date.");
                    }

                    reservation.Status = ReservationStatus.Cancelled;
                    reservation.CancelledAtUtc = DateTimeOffset.UtcNow;
                }
                else
                {
                    if (reservation.Status != ReservationStatus.Requested)
                    {
                        return DecisionError(
                            id,
                            "Only requested reservations can be approved or rejected.");
                    }

                    if (targetStatus == ReservationStatus.Approved)
                    {
                        var days = reservation.RentalDays;
                        if (reservation.AcceptedOfferId.HasValue)
                        {
                            if (!scheduledPickup.HasValue)
                            {
                                return DecisionError(
                                    id,
                                    "Enter the agreed pickup date and time.");
                            }

                            var localPickup = DateTime.SpecifyKind(
                                scheduledPickup.Value,
                                DateTimeKind.Unspecified);

                            if (DateOnly.FromDateTime(localPickup) !=
                                reservation.StartDate)
                            {
                                return DecisionError(
                                    id,
                                    "Pickup must be on the rental start date.");
                            }

                            if (lebanonTimeZone.IsInvalidTime(localPickup) ||
                                lebanonTimeZone.IsAmbiguousTime(localPickup))
                            {
                                return DecisionError(
                                    id,
                                    "Select an unambiguous valid pickup time.");
                            }

                            var pickupUtc = TimeZoneInfo.ConvertTimeToUtc(
                                localPickup,
                                lebanonTimeZone);

                            if (pickupUtc <= DateTime.UtcNow)
                            {
                                return DecisionError(
                                    id,
                                    "Pickup must be in the future.");
                            }

                            if (pickupUtc < DateTime.UtcNow.Add(ContractRules.PaymentWindow))
                            {
                                return DecisionError(id,
                                    "Scheduled pickup must allow the full payment window after approval.");
                            }

                            reservation.ScheduledPickupAtUtc =
                                new DateTimeOffset(pickupUtc);
                        }

                        if (reservation.StartDate < today ||
                            days < 1 ||
                            days > 365)
                        {
                            return DecisionError(
                                id,
                                "Approval requires a start date of today or later " +
                                "and a rental period between 1 and 365 days.");
                        }

                        if (reservation.Items.Count == 0 ||
                            reservation.Items
                                .GroupBy(item => item.EquipmentId)
                                .Any(group => group.Count() > 1))
                        {
                            return DecisionError(
                                id,
                                "The request has missing or duplicate equipment lines.");
                        }

                        decimal total = 0;

                        // Consistent ordering helps concurrent approvals
                        // access equipment in the same order.
                        foreach (var item in reservation.Items
                                     .OrderBy(item => item.EquipmentId))
                        {
                            var equipment = item.Equipment;

                            var dailyPrice = reservation.AcceptedOfferId.HasValue
                                ? item.ApprovedDailyPrice ?? 0m
                                : equipment?.DailyPrice ?? 0m;

                            if (equipment == null ||
                                item.Quantity < 1 ||
                                item.Quantity > 100000 ||
                                dailyPrice <= 0 ||
                                equipment.Currency != "USD")
                            {
                                return DecisionError(
                                    id,
                                    "One or more equipment lines are invalid.");
                            }

                            var availability =
                                await _availability.GetAsync(
                                    item.EquipmentId,
                                    reservation.StartDate,
                                    reservation.EndDate,
                                    reservation.Id);

                            if (!availability.CanBeReserved ||
                                item.Quantity >
                                    availability.AvailableQuantity)
                            {
                                return DecisionError(
                                    id,
                                    $"{item.EquipmentName}: " +
                                    (availability.Message ??
                                     $"only {availability.AvailableQuantity} " +
                                     "units are available for the full period."));
                            }

                            item.ApprovedDailyPrice = dailyPrice;

                            total += dailyPrice *
                                     item.Quantity *
                                     days;
                        }

                        if (total > 9999999999999999.99m)
                        {
                            return DecisionError(
                                id,
                                "The reservation total exceeds the supported amount.");
                        }

                        reservation.ApprovedTotal = total;
                        reservation.Currency = "USD";
                    }

                    reservation.Status = targetStatus;
                }

                reservation.DecisionReason =
                    targetStatus == ReservationStatus.Approved
                        ? null
                        : reason;

                reservation.ReviewedByUserId = reviewerId;
                reservation.ReviewedAtUtc = DateTimeOffset.UtcNow;
                if (reservation.AcceptedOfferId.HasValue)
                {
                    var acceptedOffer = reservation.AcceptedOffer
                        ?? throw new InvalidOperationException(
                            "Accepted offer is missing.");

                    if (targetStatus == ReservationStatus.Approved)
                    {
                        reservation.BookingStatus =
                            BookingStatus.AwaitingPayment;
                        reservation.BookingRevision = 1;

                        reservation.PaymentDueAtUtc =
                            DateTimeOffset.UtcNow.Add(
                                ContractRules.PaymentWindow);

                        var confirmedItems = reservation.Items
                            .Select(item => new ConfirmedBookingItem(
                                item.EquipmentId,
                                item.Quantity,
                                item.ApprovedDailyPrice!.Value,
                                item.ApprovedDailyPrice.Value *
                                    item.Quantity *
                                    reservation.RentalDays))
                            .ToList();

                        var confirmation = new RentalBookingConfirmed(
                           acceptedOffer.InquiryId,
                           acceptedOffer.Id,
                           reservation.Id,
                           reservation.ApprovedTotal!.Value,
                           reservation.Currency,
                           reservation.PaymentDueAtUtc.Value,
                           reservation.BookingRevision,
                           confirmedItems,
                           reservation.ScheduledPickupAtUtc);

                        _eventService.QueueMessage(
                            MessageTypes.RentalBookingConfirmed,
                            RoutingKeys.RentalBookingConfirmed,
                            confirmation,
                            acceptedOffer.InquiryId,
                            occurredAtUtc: reservation.ReviewedAtUtc!.Value.ToUniversalTime());
                    }
                    else if (
                        targetStatus == ReservationStatus.Rejected ||
                        (targetStatus == ReservationStatus.Cancelled &&
                         reservation.BookingStatus == null))
                    {
                        var rejection = new RentalBookingRejected(
                            acceptedOffer.InquiryId,
                            acceptedOffer.Id,
                            reason ?? "Booking rejected.");

                        _eventService.QueueMessage(
                            MessageTypes.RentalBookingRejected,
                            RoutingKeys.RentalBookingRejected,
                            rejection,
                            acceptedOffer.InquiryId);
                    }
                }
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["Success"] =
                    $"Reservation {targetStatus.ToString().ToLowerInvariant()} successfully.";

                return RedirectToAction(
                    nameof(Details),
                    new { id });
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(
                    ex,
                    "Reservation {ReservationId} changed concurrently.",
                    id);

                return DecisionError(
                    id,
                    "Another user changed this reservation. " +
                    "Review the latest details before trying again.");
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(
                    ex,
                    "Could not update reservation {ReservationId}.",
                    id);

                return DecisionError(
                    id,
                    "The decision could not be saved. " +
                    "Reload the page and try again.");
            }
            catch (Exception ex) when (SqlServerErrors.IsDeadlock(ex))
            {
                _logger.LogWarning(
                    ex,
                    "Concurrent reservation decision for {ReservationId}.",
                    id);

                return DecisionError(
                    id,
                    "Another stock or reservation change happened " +
                    "at the same time. Review and try again.");
            }
        }

        private IActionResult DecisionError(Guid id, string message)
        {
            TempData["Error"] = message;

            return RedirectToAction(
                nameof(Details),
                new { id });
        }

        private async Task LoadEquipmentOptionsAsync(
            Guid? selectedId = null)
        {
            var equipment = await _context.Equipment
                .AsNoTracking()
                .Where(e =>
                    e.IsActive &&
                    e.Category != null &&
                    e.Category.IsActive)
                .OrderBy(e => e.Name)
                .Select(e => new
                {
                    e.Id,
                    Label = e.Name + " — " + e.SKU
                })
                .ToListAsync();

            ViewData["EquipmentId"] = new SelectList(
                equipment,
                "Id",
                "Label",
                selectedId);
        }
    }
}
