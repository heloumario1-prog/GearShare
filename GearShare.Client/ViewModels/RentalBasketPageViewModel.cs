
using System.ComponentModel.DataAnnotations;
using GearShare.Client.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace GearShare.Client.ViewModels;

public sealed class RentalBasketPageViewModel
{
    [ValidateNever]
    public IReadOnlyList<RentalBasketItem> Items { get; set; }
        = Array.Empty<RentalBasketItem>();

    [ValidateNever]
    public string? CustomerEmail { get; set; }

    public Guid SubmissionToken { get; set; }

    [Required]
    [StringLength(150, MinimumLength = 2)]
    [Display(Name = "Full name")]
    public string CustomerName { get; set; } = string.Empty;

    [Phone]
    [StringLength(30)]
    [Display(Name = "Phone (optional)")]
    public string? CustomerPhone { get; set; }

    [Required]
    [DataType(DataType.Date)]
    [Display(Name = "Start date")]
    public DateOnly? StartDate { get; set; }

    [Required]
    [DataType(DataType.Date)]
    [Display(Name = "End date (exclusive)")]
    public DateOnly? EndDate { get; set; }

    [StringLength(1000)]
    [Display(Name = "Notes for staff")]
    public string? CustomerNotes { get; set; }

    public bool HasUnavailableItems =>
        Items.Any(x =>
            !x.Equipment.IsActive ||
            !x.Equipment.Category.IsActive);
}