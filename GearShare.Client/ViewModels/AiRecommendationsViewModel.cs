
using System.ComponentModel.DataAnnotations;
using GearShare.Client.Services;

namespace GearShare.Client.ViewModels;

public class AiRecommendationsViewModel
{
    [Required(ErrorMessage = "Please describe what you need.")]
    [StringLength(
        500,
        MinimumLength = 10,
        ErrorMessage = "Your description must contain 10 to 500 characters.")]
    [Display(Name = "What equipment do you need?")]
    public string? CustomerRequest { get; set; }

    public RecommendationResult? Result { get; set; }
}
