
using GearShare.Client.Models;

namespace GearShare.Client.Services;

public interface IEquipmentCatalogService
{
    Task<IReadOnlyList<Equipment>> GetEquipmentAsync(
        string? search,
        Guid? categoryId);

    Task<IReadOnlyList<EquipmentCategory>> GetCategoriesAsync();
    Task<Equipment?> GetEquipmentByIdAsync(Guid id);

}
