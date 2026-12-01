using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Admin.Services.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Controllers
{
    [Authorize(Roles = "Admin,Staff,Manager")]
    public class EquipmentCategoriesController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<EquipmentCategoriesController> _logger;
        private readonly CatalogueEventService _catalogueEventService;

        public EquipmentCategoriesController(
            ApplicationDbContext context,
            ILogger<EquipmentCategoriesController> logger,
            CatalogueEventService catalogueEventService)
        {
            _context = context;
            _logger = logger;
            _catalogueEventService = catalogueEventService;
        }

        // GET: EquipmentCategories
        public async Task<IActionResult> Index(
            string? search,
            bool? isActive)
        {
            var query = _context.EquipmentCategories
                .AsNoTracking()
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();

                query = query.Where(c =>
                    c.Name.Contains(search) ||
                    (c.Description != null &&
                     c.Description.Contains(search)));
            }

            if (isActive.HasValue)
            {
                query = query.Where(c =>
                    c.IsActive == isActive.Value);
            }

            ViewData["Search"] = search;
            ViewData["SelectedIsActive"] = isActive;

            return View(await query
                .OrderBy(c => c.Name)
                .ToListAsync());
        }

        // GET: EquipmentCategories/Details/{id}
        public async Task<IActionResult> Details(Guid? id)
        {
            var category = await FindCategoryAsync(id);

            if (category == null)
            {
                return NotFound();
            }

            return View(category);
        }

        // GET: EquipmentCategories/Create
        [Authorize(Roles = "Admin")]
        public IActionResult Create()
        {
            return View(new EquipmentCategory
            {
                IsActive = true
            });
        }

        // POST: EquipmentCategories/Create
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            [Bind("Name,Description,IsActive")]
            EquipmentCategory category)
        {
            await ValidateCategoryAsync(category);

            if (ModelState.IsValid)
            {
                category.Id = Guid.NewGuid();
                category.Revision = 1;
                category.UpdatedAtUtc = DateTimeOffset.UtcNow;

                _context.EquipmentCategories.Add(category);

                _catalogueEventService.QueueCategoryUpserted(category);

                if (await TrySaveAsync())
                {
                    TempData["Success"] =
                        "Category created successfully.";

                    return RedirectToAction(nameof(Index));
                }
            }

            return View(category);
        }

        // GET: EquipmentCategories/Edit/{id}
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Edit(Guid? id)
        {
            if (!id.HasValue)
            {
                return NotFound();
            }

            var category = await _context.EquipmentCategories
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == id.Value);

            if (category == null)
            {
                return NotFound();
            }

            return View(category);
        }

        // POST: EquipmentCategories/Edit/{id}
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            Guid? id,
            [Bind("Id,Name,Description,IsActive")]
            EquipmentCategory category)
        {
            if (!id.HasValue || id.Value != category.Id)
            {
                return NotFound();
            }

            var existing = await _context.EquipmentCategories
                .FirstOrDefaultAsync(c => c.Id == id.Value);

            if (existing == null)
            {
                return NotFound();
            }

            await ValidateCategoryAsync(category, existing.Id);

            if (ModelState.IsValid)
            {
                existing.Name = category.Name;
                existing.Description = category.Description;
                existing.IsActive = category.IsActive;

                existing.Revision++;
                existing.UpdatedAtUtc = DateTimeOffset.UtcNow;

                _catalogueEventService.QueueCategoryUpserted(existing);

                if (await TrySaveAsync())
                {
                    TempData["Success"] =
                        "Category updated successfully.";

                    return RedirectToAction(nameof(Index));
                }
            }

            return View(category);
        }

        // GET: EquipmentCategories/Delete/{id}
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(Guid? id)
        {
            var category = await FindCategoryAsync(id);

            if (category == null)
            {
                return NotFound();
            }

            return View(category);
        }

        // POST: EquipmentCategories/Delete/{id}
        [Authorize(Roles = "Admin")]
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(Guid? id)
        {
            if (!id.HasValue)
            {
                return NotFound();
            }

            var category = await _context.EquipmentCategories
                .Include(c => c.EquipmentItems)
                .FirstOrDefaultAsync(c => c.Id == id.Value);

            if (category == null)
            {
                return NotFound();
            }

            if (category.EquipmentItems.Count > 0)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "This category contains equipment. Move the equipment to another category before deactivating it.");

                return View("Delete", category);
            }

            if (!category.IsActive)
            {
                TempData["Success"] =
                    "Category is already inactive.";

                return RedirectToAction(nameof(Index));
            }

            category.IsActive = false;
            category.Revision++;
            category.UpdatedAtUtc = DateTimeOffset.UtcNow;

            _catalogueEventService.QueueCategoryUpserted(category);

            if (await TrySaveAsync())
            {
                TempData["Success"] =
                    "Category deactivated successfully.";

                return RedirectToAction(nameof(Index));
            }

            return View("Delete", category);
        }

        private async Task<EquipmentCategory?> FindCategoryAsync(Guid? id)
        {
            if (!id.HasValue)
            {
                return null;
            }

            return await _context.EquipmentCategories
                .AsNoTracking()
                .Include(c => c.EquipmentItems)
                .FirstOrDefaultAsync(c => c.Id == id.Value);
        }

        private async Task ValidateCategoryAsync(
            EquipmentCategory category,
            Guid? excludedId = null)
        {
            category.Name =
                (category.Name ?? string.Empty).Trim();

            category.Description =
                category.Description?.Trim();

            if (string.IsNullOrWhiteSpace(category.Name))
            {
                ModelState.AddModelError(
                    nameof(EquipmentCategory.Name),
                    "Enter a category name.");

                return;
            }

            var normalizedName =
                category.Name.ToUpperInvariant();

            var duplicate = await _context.EquipmentCategories
                .AnyAsync(c =>
                    c.Name.Trim().ToUpper() == normalizedName &&
                    (!excludedId.HasValue ||
                     c.Id != excludedId.Value));

            if (duplicate)
            {
                ModelState.AddModelError(
                    nameof(EquipmentCategory.Name),
                    "A category with this name already exists.");
            }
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
                    "Category update could not complete.");

                ModelState.AddModelError(
                    string.Empty,
                    "The record changed or was removed. Reload the page and try again.");
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(
                    ex,
                    "Could not save category changes.");

                ModelState.AddModelError(
                    string.Empty,
                    "The change could not be saved. A duplicate name or related equipment may prevent this operation.");
            }

            return false;
        }
    }
}