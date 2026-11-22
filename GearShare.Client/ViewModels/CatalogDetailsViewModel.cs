
using GearShare.Client.Models;

namespace GearShare.Client.ViewModels;

public class CatalogDetailsViewModel
{
    public Equipment Equipment { get; set; } = null!;

    public DateOnly? StartDate { get; set; }

    public DateOnly? EndDate { get; set; }

    public int Quantity { get; set; } = 1;

    public RentalQuote? Quote { get; set; }
}
