
using GearShare.Client.Models;

namespace GearShare.Client.Services;

public class DemoEquipmentCatalogService : IEquipmentCatalogService
{
    private static readonly EquipmentCategory Cameras = new()
    {
        Id = Guid.NewGuid(),
        Name = "Cameras"
    };

    private static readonly EquipmentCategory Projectors = new()
    {
        Id = Guid.NewGuid(),
        Name = "Projectors"
    };

    private static readonly EquipmentCategory Camping = new()
    {
        Id = Guid.NewGuid(),
        Name = "Camping Gear"
    };

    private static readonly List<EquipmentCategory> Categories =
    [
        Cameras,
        Projectors,
        Camping
    ];

    private static readonly List<Equipment> Items =
    [
        new()
        {
            Id = Guid.NewGuid(),
            Sku = "CAM-001",
            Name = "Canon EOS R6",
            Description = "Professional mirrorless camera.",
            CategoryId = Cameras.Id,
            Category = Cameras,
            DailyPrice = 35m,
            Currency = "USD"
        },
        new()
        {
            Id = Guid.NewGuid(),
            Sku = "CAM-002",
            Name = "Sony A7 IV",
            Description = "Full-frame camera for photo and video.",
            CategoryId = Cameras.Id,
            Category = Cameras,
            DailyPrice = 45m,
            Currency = "USD"
        },
        new()
        {
            Id = Guid.NewGuid(),
            Sku = "PRO-001",
            Name = "Epson Projector",
            Description = "Projector for presentations and events.",
            CategoryId = Projectors.Id,
            Category = Projectors,
            DailyPrice = 25m,
            Currency = "USD"
        },
        new()
        {
            Id = Guid.NewGuid(),
            Sku = "CAMPG-001",
            Name = "Camping Tent",
            Description = "Four-person outdoor camping tent.",
            CategoryId = Camping.Id,
            Category = Camping,
            DailyPrice = 15m,
            Currency = "USD"
        }
    ];

    public Task<IReadOnlyList<EquipmentCategory>> GetCategoriesAsync()
    {
        return Task.FromResult<IReadOnlyList<EquipmentCategory>>(
            Categories);
    }

    public Task<IReadOnlyList<Equipment>> GetEquipmentAsync(
        string? search,
        Guid? categoryId)
    {
        IEnumerable<Equipment> query =
            Items.Where(e => e.IsActive);

        if (!string.IsNullOrWhiteSpace(search))
        {
            string term = search.Trim();

            query = query.Where(e =>
                e.Name.Contains(
                    term,
                    StringComparison.OrdinalIgnoreCase)
                ||
                (e.Description?.Contains(
                    term,
                    StringComparison.OrdinalIgnoreCase) ?? false));
        }

        if (categoryId.HasValue)
        {
            query = query.Where(e =>
                e.CategoryId == categoryId.Value);
        }

        return Task.FromResult<IReadOnlyList<Equipment>>(
            query.ToList());
    }
    public Task<Equipment?> GetEquipmentByIdAsync(Guid id)
    {
        Equipment? item = Items.FirstOrDefault(e =>
            e.Id == id &&
            e.IsActive &&
            e.Category.IsActive);

        return Task.FromResult(item);
    }

}
