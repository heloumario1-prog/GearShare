using System.ComponentModel.DataAnnotations;

namespace GearShare.Admin.Models
{
    public class RentalReturnItem
    {
        public Guid Id { get; set; }

        public Guid RentalReturnId { get; set; }

        public RentalReturn? RentalReturn { get; set; }

        public Guid RentalItemId { get; set; }

        public RentalItem? RentalItem { get; set; }

        [Range(1, 100000)]
        public int ReturnedQuantity { get; set; }

        // Included in ReturnedQuantity.
        [Range(0, 100000)]
        public int DamagedQuantity { get; set; }

        [StringLength(2000)]
        [DataType(DataType.MultilineText)]
        public string? InspectionNotes { get; set; }
    }
}