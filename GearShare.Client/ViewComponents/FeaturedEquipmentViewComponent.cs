using GearShare.Client.Services;
using Microsoft.AspNetCore.Mvc;

namespace GearShare.Client.ViewComponents;

/// <summary>
/// Displays currently published catalogue equipment without duplicating the
/// catalogue's visibility rules or changing the Home controller contract.
/// </summary>
public sealed class FeaturedEquipmentViewComponent(
    IEquipmentCatalogService catalogService) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var equipment = await catalogService.GetEquipmentAsync(null, null);

        // Real listings with photos appear first; no demo or hard-coded products.
        var featured = equipment
            .OrderByDescending(item => !string.IsNullOrWhiteSpace(item.ImageUrl))
            .Take(3)
            .ToArray();

        return View(featured);
    }
}
