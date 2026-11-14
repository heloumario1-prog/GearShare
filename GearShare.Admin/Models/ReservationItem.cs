using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GearShare.Admin.Models
{
    public class ReservationItem
    {
        public Guid Id { get; set; }

        public Guid ReservationId { get; set; }

        public Reservation? Reservation { get; set; }

        public Guid EquipmentId { get; set; }

        public Equipment? Equipment { get; set; }

        [Required]
        [StringLength(150)]
        public string EquipmentName { get; set; } = string.Empty;

        [Required]
        [StringLength(50)]
        public string EquipmentSKU { get; set; } = string.Empty;

        [Range(1, 100000)]
        public int Quantity { get; set; }

        // Frozen when the reservation is approved.
        public decimal? ApprovedDailyPrice { get; set; }

        [NotMapped]
        public decimal? ApprovedLineTotal =>
            ApprovedDailyPrice.HasValue && Reservation != null
                ? ApprovedDailyPrice.Value *
                  Quantity *
                  Reservation.RentalDays
                : null;
    }
}