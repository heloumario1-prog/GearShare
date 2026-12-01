using GearShare.Client.Data;

using GearShare.Client.Services;
using GearShare.Client.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GearShare.Client.Controllers;

[Authorize(Roles = CustomerRoles.Customer)]
public sealed class AiRecommendationsController(
    GeminiRecommendationService recommendationService)
    : Controller
{
    [HttpGet]
    public IActionResult Index()
    {
        return View(new AiRecommendationsViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(
        AiRecommendationsViewModel model,
        CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        model.Result = await recommendationService.RecommendAsync(
            model.CustomerRequest,
            cancellationToken);

        return View(model);
    }
}
