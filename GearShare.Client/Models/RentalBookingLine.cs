
namespace GearShare.Client.Models;

public sealed class RentalBookingLine
{
    public Guid BookingId { get; set; }

    public RentalBooking Booking { get; set; } = null!;

    public Guid EquipmentId { get; set; }

    public string EquipmentName { get; set; } = string.Empty;

    public string EquipmentSku { get; set; } = string.Empty;

    public int Quantity { get; set; }

    public decimal DailyRate { get; set; }

    public decimal LineTotal { get; set; }
}
