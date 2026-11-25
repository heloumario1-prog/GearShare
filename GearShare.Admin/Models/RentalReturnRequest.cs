namespace GearShare.Admin.Models;

public sealed class RentalReturnRequest
{
    public Guid RentalItemId { get; set; }

    public int ReturnedQuantity { get; set; }

    public int DamagedQuantity { get; set; }

    public string? InspectionNotes { get; set; }
}