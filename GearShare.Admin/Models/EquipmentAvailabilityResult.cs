namespace GearShare.Admin.Models
{
    public class EquipmentAvailabilityResult
    {
        public Guid EquipmentId { get; init; }

        public bool Exists { get; init; }

        public bool CanBeReserved { get; init; }

        public int TotalQuantity { get; init; }

        // Highest combined usage at any point in the requested period.
        public long PeakUnavailableQuantity { get; init; }

        // Quantity that can be supplied for the entire requested period.
        public int AvailableQuantity { get; init; }

        public string? Message { get; init; }
    }
}