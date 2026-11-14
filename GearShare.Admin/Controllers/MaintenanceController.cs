using System.Data;
using GearShare.Admin.Data;
using GearShare.Admin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Controllers
{
    [Authorize(Roles = "Admin,Staff")]
    public class MaintenanceController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<MaintenanceController> _logger;

        public MaintenanceController(
            ApplicationDbContext context,
            ILogger<MaintenanceController> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<IActionResult> Index(
            string? search,
            string? status)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);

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
            var today = DateOnly.FromDateTime(DateTime.Today);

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
                    // Keep the stock check and insert in one transaction.
                    await using var transaction =
                        await _context.Database.BeginTransactionAsync(
                            IsolationLevel.Serializable);

                    var equipment = await _context.Equipment
                        .AsNoTracking()
                        .FirstOrDefaultAsync(e =>
                            e.Id == maintenance.EquipmentId);

                    if (equipment == null)
                    {
                        ModelState.AddModelError(
                            nameof(EquipmentMaintenance.EquipmentId),
                            "The selected equipment no longer exists.");
                    }
                    else if (maintenance.Quantity > equipment.TotalQuantity)
                    {
                        ModelState.AddModelError(
                            nameof(EquipmentMaintenance.Quantity),
                            $"This equipment has only {equipment.TotalQuantity} units.");
                    }
                    else
                    {
                        var overlapping = await _context
                            .EquipmentMaintenances
                            .AsNoTracking()
                            .Where(m =>
                                m.EquipmentId == maintenance.EquipmentId &&
                                !m.IsCancelled &&
                                m.StartDate < maintenance.EndDate &&
                                m.EndDate > maintenance.StartDate)
                            .ToListAsync();

                        var peakExistingQuantity = GetPeakQuantity(
                            overlapping,
                            maintenance.StartDate,
                            maintenance.EndDate);

                        var remaining =
                            equipment.TotalQuantity - peakExistingQuantity;

                        if (maintenance.Quantity > remaining)
                        {
                            ModelState.AddModelError(
                                nameof(EquipmentMaintenance.Quantity),
                                $"Other maintenance overlaps these dates. " +
                                $"You can schedule at most {Math.Max(0, remaining)} additional units.");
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
                        "Maintenance could not be saved. Reload the page and try again.");
                }
                catch (SqlException ex) when (ex.Number == 1205)
                {
                    _logger.LogWarning(
                        ex,
                        "Concurrent maintenance scheduling conflict.");

                    ModelState.AddModelError(
                        string.Empty,
                        "Another change happened at the same time. Submit the form again.");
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

            var today = DateOnly.FromDateTime(DateTime.Today);

            if (maintenance.IsCancelled)
            {
                TempData["Error"] =
                    "This maintenance record is already cancelled.";

                return RedirectToAction(nameof(Index));
            }

            if (maintenance.EndDate <= today)
            {
                TempData["Error"] =
                    "Finished maintenance is kept as history and cannot be cancelled.";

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
                    "Maintenance could not be cancelled. Reload and try again.";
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

        private static long GetPeakQuantity(
            IEnumerable<EquipmentMaintenance> records,
            DateOnly startDate,
            DateOnly endDate)
        {
            var changes = new SortedDictionary<DateOnly, long>();

            foreach (var record in records)
            {
                var start = record.StartDate < startDate
                    ? startDate
                    : record.StartDate;

                var end = record.EndDate > endDate
                    ? endDate
                    : record.EndDate;

                changes[start] =
                    changes.GetValueOrDefault(start) + record.Quantity;

                changes[end] =
                    changes.GetValueOrDefault(end) - record.Quantity;
            }

            long current = 0;
            long peak = 0;

            foreach (var change in changes.Values)
            {
                current += change;
                peak = Math.Max(peak, current);
            }

            return peak;
        }
    }
}