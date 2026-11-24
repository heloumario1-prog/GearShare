
using GearShare.Client.Services;
using GearShare.Client.ViewModels;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;


namespace GearShare.Client.Controllers;
public class CatalogController(
    IEquipmentCatalogService catalogService,
    IReservationPricingService pricingService) : Controller

{
    [HttpGet]
    public async Task<IActionResult> Index(
        string? search,
        Guid? categoryId)
    {
        if (search?.Length > 100)
        {
            return BadRequest("Search must not exceed 100 characters.");
        }

        var model = new CatalogIndexViewModel
        {
            Search = search?.Trim(),
            CategoryId = categoryId,

            Categories = await catalogService.GetCategoriesAsync(),

            Items = await catalogService.GetEquipmentAsync(
                search, categoryId)
        };

        return View(model);
    }


    [HttpGet]
    public async Task<IActionResult> Details(
        Guid id,
        DateOnly? startDate,
        DateOnly? endDate,
        int? quantity,
        bool calculate = false)
    {
        if (id == Guid.Empty)
        {
            return NotFound();
        }

        var equipment =
            await catalogService.GetEquipmentByIdAsync(id);

        if (equipment == null)
        {
            return NotFound();
        }

        var model = new CatalogDetailsViewModel
        {
            Equipment = equipment,
            StartDate = startDate,
            EndDate = endDate,
            Quantity = quantity ?? 1
        };

        if (calculate)
        {
            if (!startDate.HasValue)
            {
                ModelState.AddModelError(
                    nameof(model.StartDate),
                    "Please select a start date.");
            }

            if (!endDate.HasValue)
            {
                ModelState.AddModelError(
                    nameof(model.EndDate),
                    "Please select an end date.");
            }

            if (!quantity.HasValue)
            {
                ModelState.AddModelError(
                    nameof(model.Quantity),
                    "Please enter a quantity.");
            }

            if (ModelState.IsValid)
            {
                try
                {
                    model.Quote = pricingService.CalculateQuote(
                        equipment,
                        startDate!.Value,
                        endDate!.Value,
                        quantity!.Value);
                }
                catch (ValidationException ex)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        ex.Message);
                }
            }
        }

        return View(model);
    }

}
