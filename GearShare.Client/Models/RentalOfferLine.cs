
namespace GearShare.Client.Models;

public sealed class RentalOfferLine
{
    public Guid OfferId { get; set; }

    public RentalOffer Offer { get; set; } = null!;

    public Guid EquipmentId { get; set; }

    public int RequestedQuantity { get; set; }

    public int OfferedQuantity { get; set; }

    public decimal DailyRate { get; set; }

    public decimal LineTotal { get; set; }
}
