
namespace GearShare.Client.Models;

public sealed class RentalOfferMissingLine
{
    public Guid OfferId { get; set; }

    public RentalOffer Offer { get; set; } = null!;

    public Guid EquipmentId { get; set; }

    public int MissingQuantity { get; set; }

    public string Reason { get; set; } = string.Empty;
}
