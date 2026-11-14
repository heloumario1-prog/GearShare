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
    public class EquipmentsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<EquipmentsController> _logger;

        public EquipmentsController(
            ApplicationDbContext context,
            ILogger<EquipmentsController> logger)
        {
            _context = context;
            _logger = logger;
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
                _context.Equipment.Add(equipment);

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
                // Keep the maintenance check and stock update together.
                // Maintenance scheduling also uses Serializable isolation.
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
                    var requiredQuantity =
                        await GetRequiredMaintenanceQuantityAsync(
                            existing.Id);

                    if (equipment.TotalQuantity < requiredQuantity)
                    {
                        ModelState.AddModelError(
                            nameof(Equipment.TotalQuantity),
                            $"Total quantity cannot be below {requiredQuantity}. " +
                            "That many units are simultaneously scheduled for " +
                            "ongoing or future maintenance. Adjust those " +
                            "maintenance records before reducing stock.");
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

                    if (await TrySaveAsync())
                    {
                        await transaction.CommitAsync();

                        TempData["Success"] =
                            "Equipment updated successfully.";

                        return RedirectToAction(nameof(Index));
                    }
                }

                // Without a commit, disposal rolls back the transaction.
            }
            catch (SqlException ex) when (ex.Number == 1205)
            {
                _logger.LogWarning(
                    ex,
                    "Concurrent equipment or maintenance change for {EquipmentId}.",
                    equipment.Id);

                ModelState.AddModelError(
                    string.Empty,
                    "Another change happened at the same time. " +
                    "Submit the form again.");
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

            if (await HasMaintenanceHistoryAsync(equipment.Id))
            {
                AddMaintenanceDeletionError();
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

            // Always check again on POST.
            if (await HasMaintenanceHistoryAsync(equipment.Id))
            {
                AddMaintenanceDeletionError();

                return View("Delete", equipment);
            }

            _context.Equipment.Remove(equipment);

            if (await TrySaveAsync())
            {
                TempData["Success"] =
                    "Equipment deleted successfully.";

                return RedirectToAction(nameof(Index));
            }

            return View("Delete", equipment);
        }

        private async Task LoadCategoryOptionsAsync(
            Guid? selectedCategoryId = null)
        {
            // Keep an existing inactive category selectable when editing.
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

            // New selections must be active. Editing may retain
            // the equipment's original inactive category.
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

        private async Task<long> GetRequiredMaintenanceQuantityAsync(
            Guid equipmentId)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);

            // Finished and cancelled maintenance does not block stock.
            var records = await _context.EquipmentMaintenances
                .AsNoTracking()
                .Where(m =>
                    m.EquipmentId == equipmentId &&
                    !m.IsCancelled &&
                    m.EndDate > today)
                .Select(m => new
                {
                    m.StartDate,
                    m.EndDate,
                    m.Quantity
                })
                .ToListAsync();

            var changes = new SortedDictionary<DateOnly, long>();

            foreach (var record in records)
            {
                // Only ongoing and future dates matter.
                var start = record.StartDate < today
                    ? today
                    : record.StartDate;

                changes[start] =
                    changes.GetValueOrDefault(start) + record.Quantity;

                // End dates are excluded from maintenance.
                changes[record.EndDate] =
                    changes.GetValueOrDefault(record.EndDate) -
                    record.Quantity;
            }

            long currentQuantity = 0;
            long peakQuantity = 0;

            foreach (var change in changes.Values)
            {
                currentQuantity += change;

                peakQuantity = Math.Max(
                    peakQuantity,
                    currentQuantity);
            }

            return peakQuantity;
        }

        private Task<bool> HasMaintenanceHistoryAsync(Guid equipmentId)
        {
            // Include finished and cancelled records to preserve history.
            return _context.EquipmentMaintenances
                .AnyAsync(m => m.EquipmentId == equipmentId);
        }

        private void AddMaintenanceDeletionError()
        {
            ModelState.AddModelError(
                string.Empty,
                "This equipment has maintenance history and cannot be deleted. " +
                "To stop offering it for rental, edit the equipment and " +
                "turn off Active instead.");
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
                    "The SKU may already exist, or related records " +
                    "such as maintenance history may prevent this operation.");
            }

            return false;
        }
    }
}