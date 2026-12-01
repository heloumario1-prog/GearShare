using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Admin.Services.Messaging;
using GearShare.Admin.Services;
using Microsoft.Data.SqlClient;
using GearShare.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using AdminRentalStatus = GearShare.Admin.Models.RentalStatus;
using ContractRentalStatus = GearShare.Contracts.RentalStatus;

namespace GearShare.Admin.Controllers;

[Authorize(Roles = "Admin,Staff,Manager")]
public class RentalsController(
    ApplicationDbContext context,
    CatalogueEventService eventService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var rentals = await context.Rentals
            .AsNoTracking()
            .Include(r => r.Reservation)
            .Include(r => r.Items)
            .OrderByDescending(r => r.PickedUpAtUtc)
            .ToListAsync();

        return View(rentals);
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id)
    {
        var rental = await context.Rentals
            .AsNoTracking()
            .Include(r => r.Reservation)
            .Include(r => r.Items)
                .ThenInclude(i => i.ReservationItem)
                    .ThenInclude(i => i!.Equipment)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (rental == null)
        {
            return NotFound();
        }

        ViewBag.ReturnHistory = await context.RentalReturns
            .AsNoTracking()
            .Where(r => r.RentalId == id)
            .Include(r => r.Items)
                .ThenInclude(i => i.RentalItem)
                    .ThenInclude(i => i!.ReservationItem)
                        .ThenInclude(i => i!.Equipment)
            .OrderByDescending(r => r.ReturnedAtUtc)
            .ToListAsync();

        return View(rental);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Pickup(
        Guid id,
        Guid operationId)
    {
        if (operationId == Guid.Empty)
        {
            return BadRequest("Invalid operation ID.");
        }

        var userId = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Forbid();
        }

        try
        {
            await using var transaction =
                await context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var reservation = await context.Reservations
                .Include(r => r.Items)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (reservation == null)
            {
                return NotFound();
            }

            var existingRental = await context.Rentals
                .FirstOrDefaultAsync(r => r.ReservationId == id);

            if (existingRental != null)
            {
                return RedirectToAction(
                    nameof(Details),
                    new { id = existingRental.Id });
            }

            if (await context.Rentals.AnyAsync(
                r => r.PickupOperationId == operationId))
            {
                return BadRequest("Operation ID already used.");
            }

            if (reservation.Status != ReservationStatus.Approved)
            {
                return PickupError(
                    id,
                    "Only approved reservations can be picked up.");
            }

            if (reservation.AcceptedOfferId.HasValue &&
                reservation.BookingStatus != BookingStatus.Paid)
            {
                return PickupError(
                    id,
                    "The customer must complete payment before pickup.");
            }

            var now = DateTimeOffset.UtcNow;

            var lebanonNow = TimeZoneInfo.ConvertTime(
                now,
                TimeZoneInfo.FindSystemTimeZoneById("Asia/Beirut"));

            var today = DateOnly.FromDateTime(
                lebanonNow.DateTime);

            if (today < reservation.StartDate ||
                today >= reservation.EndDate)
            {
                return PickupError(
                    id,
                    "Pickup must occur within the rental period.");
            }

            if (reservation.Items.Count == 0 ||
                reservation.Items.Any(i => i.Quantity <= 0))
            {
                return PickupError(
                    id,
                    "The reservation has invalid equipment lines.");
            }

            var availability = new EquipmentAvailabilityService(context);

            foreach (var group in reservation.Items.GroupBy(i => i.EquipmentId).OrderBy(g => g.Key))
            {
                var stock = await availability.GetAsync(
                    group.Key, today, reservation.EndDate, reservation.Id,
                    allowInactiveForFulfillment: reservation.AcceptedOfferId.HasValue);

                if (!stock.CanBeReserved || group.Sum(i => (long)i.Quantity) > stock.AvailableQuantity)
                {
                    return PickupError(id,
                        "Insufficient available stock for " + group.First().EquipmentName + ".");
                }
            }

            var rental = new Rental
            {
                Id = Guid.NewGuid(),
                ReservationId = reservation.Id,
                Revision = 1,
                Status = AdminRentalStatus.PickedUp,
                PickedUpAtUtc = now,
                LastChangedAtUtc = now,
                PickedUpByUserId = userId,
                PickedUpByName = User.Identity?.Name ?? userId,
                PickupOperationId = operationId,
                PickupRequestHash = Convert.ToHexString(
                    SHA256.HashData(
                        Encoding.UTF8.GetBytes(id.ToString())))
            };

            foreach (var item in reservation.Items)
            {
                rental.Items.Add(new RentalItem
                {
                    Id = Guid.NewGuid(),
                    RentalId = rental.Id,
                    ReservationItemId = item.Id,
                    PickedUpQuantity = item.Quantity,
                    ReturnedQuantity = 0,
                    DamagedQuantity = 0
                });
            }

            context.Rentals.Add(rental);

            if (reservation.AcceptedOfferId.HasValue)
            {
                var statusChanged = new RentalStatusChanged(
                    reservation.Id,
                    ContractRentalStatus.PickedUp,
                    rental.Revision,
                    now);

                eventService.QueueMessage(
                    MessageTypes.RentalStatusChanged,
                    RoutingKeys.RentalStatusChanged,
                    statusChanged,
                    reservation.Id);
            }

            await context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["Success"] =
                "Equipment pickup recorded successfully.";

            return RedirectToAction(
                nameof(Details),
                new { id = rental.Id });
        }
        catch (DbUpdateConcurrencyException)
        {
            return PickupError(id, "The record changed. Refresh and try again.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && sql.Number is 1205 or 2601 or 2627)
        {
            return PickupError(id, "A conflicting operation occurred. Refresh and try again.");
        }
        catch (SqlException ex) when (ex.Number == 1205)
        {
            return PickupError(id, "A conflicting operation occurred. Refresh and try again.");
        }
    }
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Return(
    Guid id,
    Guid operationId,
    List<RentalReturnRequest> items)
    {
        if (operationId == Guid.Empty || !ModelState.IsValid)
        {
            return BadRequest("Invalid return request.");
        }

        var userId = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Forbid();
        }

        try
        {
            await using var transaction =
                await context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            var rental = await context.Rentals
                .Include(r => r.Reservation)
                .Include(r => r.Items)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (rental == null)
            {
                return NotFound();
            }

            if (items == null ||
                items.Any(i => i.ReturnedQuantity < 0 ||
                               i.DamagedQuantity < 0 ||
                               i.DamagedQuantity > i.ReturnedQuantity))
            {
                return ReturnError(id, "Invalid return quantities.");
            }

            var returnedItems = items
                .Where(i => i.ReturnedQuantity > 0)
                .ToList();

            if (returnedItems.Count == 0)
            {
                return ReturnError(id, "Enter at least one returned quantity.");
            }

            if (returnedItems.Select(i => i.RentalItemId)
                .Distinct().Count() != returnedItems.Count)
            {
                return ReturnError(id, "Duplicate rental items.");
            }

            var requestHash = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(
                    System.Text.Json.JsonSerializer.Serialize(
                        returnedItems.OrderBy(i => i.RentalItemId)))));

            var previousReturn = await context.RentalReturns
                .FirstOrDefaultAsync(r => r.OperationId == operationId);

            if (previousReturn != null)
            {
                if (previousReturn.RentalId != id || previousReturn.RequestHash != requestHash)
                {
                    return BadRequest("Operation ID already used for a different return.");
                }

                return RedirectToAction(nameof(Details), new { id });
            }

            if (rental.Status == AdminRentalStatus.Returned)
            {
                return ReturnError(id, "This rental is already returned.");
            }

            foreach (var input in returnedItems)
            {
                var item = rental.Items.FirstOrDefault(
                    i => i.Id == input.RentalItemId);

                if (item == null ||
                    input.ReturnedQuantity > item.OutstandingQuantity)
                {
                    return ReturnError(id, "Returned quantity exceeds outstanding quantity.");
                }

                if (input.InspectionNotes?.Length > 2000 ||
                    (input.DamagedQuantity > 0 &&
                     string.IsNullOrWhiteSpace(input.InspectionNotes)))
                {
                    return ReturnError(id, "Provide valid inspection notes for damaged equipment.");
                }
            }

            var now = DateTimeOffset.UtcNow;

            var returnRecord = new RentalReturn
            {
                Id = Guid.NewGuid(),
                RentalId = rental.Id,
                ReturnedAtUtc = now,
                ReceivedByUserId = userId,
                ReceivedByName = User.Identity?.Name ?? userId,
                OperationId = operationId,
                RequestHash = requestHash
            };

            foreach (var input in returnedItems)
            {
                var item = rental.Items.Single(
                    i => i.Id == input.RentalItemId);

                item.ReturnedQuantity += input.ReturnedQuantity;
                item.DamagedQuantity += input.DamagedQuantity;

                returnRecord.Items.Add(new RentalReturnItem
                {
                    Id = Guid.NewGuid(),
                    RentalReturnId = returnRecord.Id,
                    RentalItemId = item.Id,
                    ReturnedQuantity = input.ReturnedQuantity,
                    DamagedQuantity = input.DamagedQuantity,
                    InspectionNotes = input.InspectionNotes?.Trim()
                });
            }

            context.RentalReturns.Add(returnRecord);

            var fullyReturned = rental.Items.All(
                i => i.OutstandingQuantity == 0);

            rental.Status = fullyReturned
                ? AdminRentalStatus.Returned
                : AdminRentalStatus.PartiallyReturned;

            rental.ReturnedAtUtc = fullyReturned ? now : null;
            rental.LastChangedAtUtc = now;
            rental.Revision++;

            if (rental.Reservation?.AcceptedOfferId.HasValue == true)
            {
                var statusChanged = new RentalStatusChanged(
                    rental.ReservationId,
                    fullyReturned
                        ? ContractRentalStatus.Returned
                        : ContractRentalStatus.PartiallyReturned,
                    rental.Revision,
                    now);

                eventService.QueueMessage(
                    MessageTypes.RentalStatusChanged,
                    RoutingKeys.RentalStatusChanged,
                    statusChanged,
                    rental.ReservationId);
            }

            await context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["Success"] = fullyReturned
                ? "All equipment returned successfully."
                : "Partial return recorded successfully.";

            return RedirectToAction(nameof(Details), new { id });
        }
        catch (DbUpdateConcurrencyException)
        {
            return ReturnError(id, "The record changed. Refresh and try again.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && sql.Number is 1205 or 2601 or 2627)
        {
            return ReturnError(id, "A conflicting operation occurred. Refresh and try again.");
        }
        catch (SqlException ex) when (ex.Number == 1205)
        {
            return ReturnError(id, "A conflicting operation occurred. Refresh and try again.");
        }
    }

    private IActionResult ReturnError(Guid id, string message)
    {
        TempData["Error"] = message;

        return RedirectToAction(nameof(Details), new { id });
    }
    private IActionResult PickupError(
        Guid id,
        string message)
    {
        TempData["Error"] = message;

        return RedirectToAction(
            "Details",
            "Reservations",
            new { id });
    }
}
