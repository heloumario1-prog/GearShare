
namespace GearShare.Client.Models;

public sealed class RentalInquiryLine
{
    public Guid InquiryId { get; set; }

    public RentalInquiry Inquiry { get; set; } = null!;

    public Guid EquipmentId { get; set; }

    // Preserve what the customer saw at submission.
    public string EquipmentName { get; set; } = string.Empty;

    public string EquipmentSku { get; set; } = string.Empty;

    public int Quantity { get; set; }

    public decimal EstimatedDailyRate { get; set; }

    public decimal EstimatedLineTotal { get; set; }
}