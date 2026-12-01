using System.Data;
using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Admin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Controllers
{
    [Authorize(Roles = "Admin,Staff,Manager")]
    public class MaintenanceController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly EquipmentAvailabilityService _availability;
        private readonly ILogger<MaintenanceController> _logger;

        public MaintenanceController(
            ApplicationDbContext context,
            EquipmentAvailabilityService availability,
            ILogger<MaintenanceController> logger)
        {
            _context = context;
            _availability = availability;
            _logger = logger;
        }

        public async Task<IActionResult> Index(
            string? search,
            string? status)
        {
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Beirut")).DateTime);

            var query = _context.EquipmentMaintenances
                .AsNoTracking()
                .Include(m => m.Equipment)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();

                query = query.Where(m =>
                    m.Equipment != null &&
                    (m.Equipment.Name.Contains(search) ||
                     m.Equipment.SKU.Contains(search)));
            }

            status = status?.Trim().ToLowerInvariant();

            switch (status)
            {
                case "scheduled":
                    query = query.Where(m =>
                        !m.IsCancelled &&
                        m.StartDate > today);
                    break;

                case "ongoing":
                    query = query.Where(m =>
                        !m.IsCancelled &&
                        m.StartDate <= today &&
                        m.EndDate > today);
                    break;

                case "finished":
                    query = query.Where(m =>
                        !m.IsCancelled &&
                        m.EndDate <= today);
                    break;

                case "cancelled":
                    query = query.Where(m => m.IsCancelled);
                    break;

                default:
                    status = null;
                    break;
            }

            ViewData["Search"] = search;
            ViewData["SelectedStatus"] = status;

            return View(await query
                .OrderBy(m => m.IsCancelled)
                .ThenByDescending(m => m.StartDate)
                .ThenBy(m => m.Equipment!.Name)
                .ToListAsync());
        }

        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Create(Guid? equipmentId)
        {
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Beirut")).DateTime);

            var model = new EquipmentMaintenance
            {
                EquipmentId = equipmentId ?? Guid.Empty,
                StartDate = today,
                EndDate = today.AddDays(1),
                Quantity = 1
            };

            await LoadEquipmentAsync(model.EquipmentId);

            return View(model);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            [Bind("EquipmentId,Quantity,StartDate,EndDate,Reason")]
            EquipmentMaintenance maintenance)
        {
            maintenance.Reason =
                (maintenance.Reason ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(maintenance.Reason))
            {
                ModelState.AddModelError(
                    nameof(EquipmentMaintenance.Reason),
                    "Enter the maintenance reason.");
            }

            if (ModelState.IsValid)
            {
                try
                {
                    // The availability check and insert must succeed
                    // together, without another transaction taking stock.
                    await using var transaction =
                        await _context.Database.BeginTransactionAsync(
                            IsolationLevel.Serializable);

                    var availability = await _availability.GetAsync(
                        maintenance.EquipmentId,
                        maintenance.StartDate,
                        maintenance.EndDate);

                    if (!availability.Exists)
                    {
                        ModelState.AddModelError(
                            nameof(EquipmentMaintenance.EquipmentId),
                            "The selected equipment no longer exists.");
                    }
                    else
                    {
                        // Maintenance is allowed for inactive equipment.
                        // Use physical stock and combined commitments,
                        // rather than whether equipment can be rented.
                        var remaining = Math.Max(
                            0L,
                            (long)availability.TotalQuantity -
                            availability.PeakUnavailableQuantity);

                        if (maintenance.Quantity > remaining)
                        {
                            ModelState.AddModelError(
                                nameof(EquipmentMaintenance.Quantity),
                                $"Only {remaining} units can be scheduled " +
                                "for maintenance throughout these dates. " +
                                "Approved reservations and existing " +
                                "maintenance already use the remaining stock.");
                        }
                    }

                    if (ModelState.IsValid)
                    {
                        maintenance.Id = Guid.NewGuid();
                        maintenance.CreatedAtUtc = DateTimeOffset.UtcNow;
                        maintenance.IsCancelled = false;
                        maintenance.CancelledAtUtc = null;

                        _context.EquipmentMaintenances.Add(maintenance);

                        await _context.SaveChangesAsync();
                        await transaction.CommitAsync();

                        TempData["Success"] =
                            "Maintenance scheduled successfully.";

                        return RedirectToAction(nameof(Index));
                    }
                }
                catch (DbUpdateException ex)
                {
                    _logger.LogError(
                        ex,
                        "Could not schedule maintenance.");

                    ModelState.AddModelError(
                        string.Empty,
                        "Maintenance could not be saved. " +
                        "Reload the page and try again.");
                }
                catch (Exception ex) when (SqlServerErrors.IsDeadlock(ex))
                {
                    _logger.LogWarning(
                        ex,
                        "Concurrent maintenance or reservation change.");

                    ModelState.AddModelError(
                        string.Empty,
                        "Another stock or reservation change happened " +
                        "at the same time. Submit the form again.");
                }
            }

            await LoadEquipmentAsync(maintenance.EquipmentId);

            return View(maintenance);
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(Guid id)
        {
            var maintenance = await _context.EquipmentMaintenances
                .FirstOrDefaultAsync(m => m.Id == id);

            if (maintenance == null)
            {
                return NotFound();
            }

            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Beirut")).DateTime);

            if (maintenance.IsCancelled)
            {
                TempData["Error"] =
                    "This maintenance record is already cancelled.";

                return RedirectToAction(nameof(Index));
            }

            if (maintenance.EndDate <= today)
            {
                TempData["Error"] =
                    "Finished maintenance is kept as history " +
                    "and cannot be cancelled.";

                return RedirectToAction(nameof(Index));
            }

            maintenance.IsCancelled = true;
            maintenance.CancelledAtUtc = DateTimeOffset.UtcNow;

            try
            {
                await _context.SaveChangesAsync();

                TempData["Success"] =
                    "Maintenance cancelled successfully.";
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(
                    ex,
                    "Could not cancel maintenance {MaintenanceId}.",
                    id);

                TempData["Error"] =
                    "Maintenance could not be cancelled. " +
                    "Reload and try again.";
            }

            return RedirectToAction(nameof(Index));
        }

        private async Task LoadEquipmentAsync(Guid selectedId)
        {
            var equipment = await _context.Equipment
                .AsNoTracking()
                .OrderBy(e => e.Name)
                .Select(e => new
                {
                    e.Id,
                    Label = e.Name + " — " + e.SKU +
                            " (" + e.TotalQuantity + " units)"
                })
                .ToListAsync();

            ViewData["EquipmentId"] = new SelectList(
                equipment,
                "Id",
                "Label",
                selectedId);

            ViewData["HasEquipment"] = equipment.Count > 0;
        }
    }
}
