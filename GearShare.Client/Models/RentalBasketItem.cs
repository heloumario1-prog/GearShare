
namespace GearShare.Client.Models;

public sealed class RentalBasketItem
{
    public string CustomerId { get; set; } = string.Empty;

    public Guid EquipmentId { get; set; }

    public Equipment Equipment { get; set; } = null!;

    public int Quantity { get; set; }

    public DateTime AddedAtUtc { get; set; } = DateTime.UtcNow;
}
