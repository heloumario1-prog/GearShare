using GearShare.Client.Models;
using GearShare.Client.Repositories;
namespace GearShare.Client.Services;
public class EfEquipmentCatalogService(IEquipmentCatalogRepository repository) : IEquipmentCatalogService
{
    public Task<IReadOnlyList<EquipmentCategory>> GetCategoriesAsync() => repository.GetCategoriesAsync();
    public Task<IReadOnlyList<Equipment>> GetEquipmentAsync(string? search, Guid? categoryId) => repository.GetEquipmentAsync(search, categoryId);
    public Task<Equipment?> GetEquipmentByIdAsync(Guid id) => repository.GetEquipmentByIdAsync(id);
}
