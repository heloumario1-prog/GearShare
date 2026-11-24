
using GearShare.Client.Models;

namespace GearShare.Client.ViewModels;

public class CatalogIndexViewModel
{
    public string? Search { get; set; }

    public Guid? CategoryId { get; set; }

    public IReadOnlyList<EquipmentCategory> Categories { get; set; }
        = [];

    public IReadOnlyList<Equipment> Items { get; set; }
        = [];
}