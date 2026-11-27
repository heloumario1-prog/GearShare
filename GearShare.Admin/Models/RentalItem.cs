using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GearShare.Admin.Models
{
    public class RentalItem
    {
        public Guid Id { get; set; }

        public Guid RentalId { get; set; }

        public Rental? Rental { get; set; }

        public Guid ReservationItemId { get; set; }

        public ReservationItem? ReservationItem { get; set; }

        [Range(1, 100000)]
        public int PickedUpQuantity { get; set; }

        // Includes both clean and damaged returned units.
        [Range(0, 100000)]
        public int ReturnedQuantity { get; set; }

        // A subset of ReturnedQuantity.
        [Range(0, 100000)]
        public int DamagedQuantity { get; set; }

        [NotMapped]
        public int OutstandingQuantity =>
            PickedUpQuantity - ReturnedQuantity;
    }
}