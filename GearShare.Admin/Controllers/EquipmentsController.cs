using System.Data;
using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Admin.Services;
using GearShare.Admin.Services.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Controllers
{
    [Authorize(Roles = "Admin,Staff,Manager")]
    public class EquipmentsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly EquipmentAvailabilityService _availability;
        private readonly ILogger<EquipmentsController> _logger;
        private readonly CatalogueEventService _catalogueEventService;

        public EquipmentsController(
            ApplicationDbContext context,
            EquipmentAvailabilityService availability,
            ILogger<EquipmentsController> logger,
            CatalogueEventService catalogueEventService)
        {
            _context = context;
            _availability = availability;
            _logger = logger;
            _catalogueEventService = catalogueEventService;
        }

        // GET: Equipments
        public async Task<IActionResult> Index(
            string? search,
            Guid? categoryId,
            bool? isActive)
        {
            var query = _context.Equipment
                .AsNoTracking()
                .Include(e => e.Category)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();

                query = query.Where(e =>
                    e.Name.Contains(search) ||
                    e.SKU.Contains(search));
            }

            if (categoryId.HasValue)
            {
                query = query.Where(e =>
                    e.CategoryId == categoryId.Value);
            }

            if (isActive.HasValue)
            {
                query = query.Where(e =>
                    e.IsActive == isActive.Value);
            }

            ViewData["Search"] = search;
            ViewData["SelectedCategoryId"] = categoryId;
            ViewData["SelectedIsActive"] = isActive;

            ViewData["Categories"] = new SelectList(
                await _context.EquipmentCategories
                    .AsNoTracking()
                    .OrderBy(c => c.Name)
                    .ToListAsync(),
                "Id",
                "Name",
                categoryId);

            return View(await query
                .OrderBy(e => e.Name)
                .ToListAsync());
        }

        // GET: Equipments/Details/{id}
        public async Task<IActionResult> Details(Guid? id)
        {
            if (!id.HasValue)
            {
                return NotFound();
            }

            var equipment = await _context.Equipment
                .AsNoTracking()
                .Include(e => e.Category)
                .FirstOrDefaultAsync(e => e.Id == id.Value);

            if (equipment == null)
            {
                return NotFound();
            }

            return View(equipment);
        }

        // GET: Equipments/Create
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Create()
        {
            await LoadCategoryOptionsAsync();

            return View(new Equipment
            {
                Currency = "USD",
                IsActive = true
            });
        }

        // POST: Equipments/Create
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            [Bind("SKU,Name,Description,CategoryId,DailyPrice,Currency,ImageUrl,TotalQuantity,IsActive")]
            Equipment equipment)
        {
            await ValidateEquipmentAsync(equipment);

            if (ModelState.IsValid)
            {
                equipment.Id = Guid.NewGuid();
                equipment.Revision = 1;
                equipment.UpdatedAtUtc = DateTimeOffset.UtcNow;
                _context.Equipment.Add(equipment);
                _catalogueEventService.QueueEquipmentUpserted(equipment);

                if (await TrySaveAsync())
                {
                    TempData["Success"] =
                        "Equipment created successfully.";

                    return RedirectToAction(nameof(Index));
                }
            }

            await LoadCategoryOptionsAsync(equipment.CategoryId);

            return View(equipment);
        }

        // GET: Equipments/Edit/{id}
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Edit(Guid? id)
        {
            if (!id.HasValue)
            {
                return NotFound();
            }

            var equipment = await _context.Equipment
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == id.Value);

            if (equipment == null)
            {
                return NotFound();
            }

            await LoadCategoryOptionsAsync(equipment.CategoryId);

            return View(equipment);
        }

        // POST: Equipments/Edit/{id}
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            Guid? id,
            [Bind("Id,SKU,Name,Description,CategoryId,DailyPrice,Currency,ImageUrl,TotalQuantity,IsActive")]
            Equipment equipment)
        {
            if (!id.HasValue || id.Value != equipment.Id)
            {
                return NotFound();
            }

            try
            {
                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable);

                var existing = await _context.Equipment
                    .FirstOrDefaultAsync(e => e.Id == id.Value);

                if (existing == null)
                {
                    return NotFound();
                }

                await ValidateEquipmentAsync(
                    equipment,
                    existing.Id,
                    existing.CategoryId);

                if (ModelState.IsValid)
                {
                    var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Beirut")).DateTime);

                    // Inspect every ongoing and future commitment.
                    // This reads date boundaries; it does not loop
                    // through every day up to DateOnly.MaxValue.
                    var availability = await _availability.GetAsync(
                        existing.Id,
                        today,
                        DateOnly.MaxValue);

                    var requiredQuantity =
                        availability.PeakUnavailableQuantity;

                    if (equipment.TotalQuantity < requiredQuantity)
                    {
                        ModelState.AddModelError(
                            nameof(Equipment.TotalQuantity),
                            $"Total quantity cannot be below {requiredQuantity}. " +
                            "That many units are simultaneously committed " +
                            "to approved reservations and maintenance. " +
                            "Resolve those commitments before reducing stock.");
                    }
                }

                if (ModelState.IsValid)
                {
                    existing.SKU = equipment.SKU;
                    existing.Name = equipment.Name;
                    existing.Description = equipment.Description;
                    existing.CategoryId = equipment.CategoryId;
                    existing.DailyPrice = equipment.DailyPrice;
                    existing.Currency = equipment.Currency;
                    existing.ImageUrl = equipment.ImageUrl;
                    existing.TotalQuantity = equipment.TotalQuantity;
                    existing.IsActive = equipment.IsActive;
                    existing.Revision++;
                    existing.UpdatedAtUtc = DateTimeOffset.UtcNow;

                    _catalogueEventService.QueueEquipmentUpserted(existing);

                    if (await TrySaveAsync())
                    {
                        await transaction.CommitAsync();

                        TempData["Success"] =
                            "Equipment updated successfully.";

                        return RedirectToAction(nameof(Index));
                    }
                }
            }
            catch (Exception ex) when (SqlServerErrors.IsDeadlock(ex))
            {
                _logger.LogWarning(
                    ex,
                    "Concurrent stock or reservation change for {EquipmentId}.",
                    equipment.Id);

                ModelState.AddModelError(
                    string.Empty,
                    "Another stock or reservation change happened " +
                    "at the same time. Submit the form again.");
            }

            await LoadCategoryOptionsAsync(equipment.CategoryId);

            return View(equipment);
        }

        // GET: Equipments/Delete/{id}
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(Guid? id)
        {
            if (!id.HasValue)
            {
                return NotFound();
            }

            var equipment = await _context.Equipment
                .AsNoTracking()
                .Include(e => e.Category)
                .FirstOrDefaultAsync(e => e.Id == id.Value);

            if (equipment == null)
            {
                return NotFound();
            }

            if (await HasProtectedHistoryAsync(equipment.Id))
            {
                AddHistoryDeletionError();
            }

            return View(equipment);
        }

        // POST: Equipments/Delete/{id}
        [Authorize(Roles = "Admin")]
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(Guid? id)
        {
            if (!id.HasValue)
            {
                return NotFound();
            }

            var equipment = await _context.Equipment
                .Include(e => e.Category)
                .FirstOrDefaultAsync(e => e.Id == id.Value);

            if (equipment == null)
            {
                return NotFound();
            }

            // Recheck on POST, regardless of what the page displayed.
            if (await HasProtectedHistoryAsync(equipment.Id))
            {
                AddHistoryDeletionError();

                return View("Delete", equipment);
            }

            if (!equipment.IsActive)
            {
                TempData["Success"] = "Equipment is already inactive.";
                return RedirectToAction(nameof(Index));
            }

            equipment.IsActive = false;
            equipment.Revision++;
            equipment.UpdatedAtUtc = DateTimeOffset.UtcNow;

            _catalogueEventService.QueueEquipmentUpserted(equipment);

            if (await TrySaveAsync())
            {
                TempData["Success"] =
                    "Equipment deactivated successfully.";

                return RedirectToAction(nameof(Index));
            }

            return View("Delete", equipment);
        }

        private async Task LoadCategoryOptionsAsync(
            Guid? selectedCategoryId = null)
        {
            var categories = await _context.EquipmentCategories
                .AsNoTracking()
                .Where(c =>
                    c.IsActive ||
                    c.Id == selectedCategoryId)
                .OrderBy(c => c.Name)
                .ToListAsync();

            ViewData["CategoryId"] = new SelectList(
                categories,
                "Id",
                "Name",
                selectedCategoryId);

            ViewData["HasCategories"] =
                categories.Any(c => c.IsActive);
        }

        private async Task ValidateEquipmentAsync(
            Equipment equipment,
            Guid? excludedId = null,
            Guid? originalCategoryId = null)
        {
            equipment.SKU = (equipment.SKU ?? string.Empty)
                .Trim()
                .ToUpperInvariant();

            equipment.Name =
                (equipment.Name ?? string.Empty).Trim();

            equipment.Description = equipment.Description?.Trim();

            if (string.IsNullOrWhiteSpace(equipment.SKU))
            {
                ModelState.AddModelError(
                    nameof(Equipment.SKU),
                    "Enter an equipment SKU.");
            }

            if (string.IsNullOrWhiteSpace(equipment.Name))
            {
                ModelState.AddModelError(
                    nameof(Equipment.Name),
                    "Enter an equipment name.");
            }

            var duplicateSku = await _context.Equipment
                .AnyAsync(e =>
                    e.SKU == equipment.SKU &&
                    (!excludedId.HasValue ||
                     e.Id != excludedId.Value));

            if (duplicateSku)
            {
                ModelState.AddModelError(
                    nameof(Equipment.SKU),
                    "This SKU already exists.");
            }

            var validCategory = await _context.EquipmentCategories
                .AnyAsync(c =>
                    c.Id == equipment.CategoryId &&
                    (c.IsActive ||
                     c.Id == originalCategoryId));

            if (!validCategory)
            {
                ModelState.AddModelError(
                    nameof(Equipment.CategoryId),
                    "Select a valid active category.");
            }
        }

        private async Task<bool> HasProtectedHistoryAsync(
            Guid equipmentId)
        {
            var hasMaintenance = await _context.EquipmentMaintenances
                .AnyAsync(m => m.EquipmentId == equipmentId);

            if (hasMaintenance)
            {
                return true;
            }

            // All reservation statuses preserve history,
            // including rejected and cancelled requests.
            return await _context.ReservationItems
                .AnyAsync(item => item.EquipmentId == equipmentId);
        }

        private void AddHistoryDeletionError()
        {
            ModelState.AddModelError(
                string.Empty,
                "This equipment has reservation or maintenance history " +
                "and cannot be deleted. To stop offering it for new rentals, " +
                "edit the equipment and turn off Active instead. " +
                "Existing approved reservations remain in place.");
        }

        private async Task<bool> TrySaveAsync()
        {
            try
            {
                await _context.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(
                    ex,
                    "Equipment update could not complete.");

                ModelState.AddModelError(
                    string.Empty,
                    "The record changed or was removed. " +
                    "Reload the page and try again.");
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(
                    ex,
                    "Could not save equipment changes.");

                ModelState.AddModelError(
                    string.Empty,
                    "The change could not be saved. " +
                    "The SKU may already exist, or reservation " +
                    "or maintenance history may prevent this operation.");
            }

            return false;
        }
    }
}
