
using GearShare.Client.Data;
using GearShare.Client.Models;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Repositories;

public interface IEquipmentCatalogRepository : GearShare.Client.Services.IEquipmentCatalogService { }
public class EquipmentCatalogRepository(
    ApplicationDbContext context) : IEquipmentCatalogRepository
{
    public async Task<IReadOnlyList<EquipmentCategory>>
        GetCategoriesAsync()
    {
        return await context.EquipmentCategories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<Equipment>>
        GetEquipmentAsync(string? search, Guid? categoryId)
    {
        var query = context.Equipments
            .AsNoTracking()
            .Include(e => e.Category)
            .Where(e => e.IsActive && e.Category.IsActive);

        if (!string.IsNullOrWhiteSpace(search))
        {
            string term = search.Trim();

            query = query.Where(e =>
                e.Name.Contains(term) ||
                (e.Description != null &&
                 e.Description.Contains(term)));
        }

        if (categoryId.HasValue)
        {
            query = query.Where(e =>
                e.CategoryId == categoryId.Value);
        }

        return await query
            .OrderBy(e => e.Name)
            .ToListAsync();
    }
    public async Task<Equipment?> GetEquipmentByIdAsync(Guid id)
    {
        return await context.Equipments
            .AsNoTracking()
            .Include(e => e.Category)
            .SingleOrDefaultAsync(e =>
                e.Id == id &&
                e.IsActive &&
                e.Category.IsActive);
    }


}
