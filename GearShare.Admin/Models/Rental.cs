using System.ComponentModel.DataAnnotations;

namespace GearShare.Admin.Models
{
    public class Rental
    {
        public Guid Id { get; set; }

        public Guid ReservationId { get; set; }
        public long Revision { get; set; } = 1;

        public Reservation? Reservation { get; set; }

        public RentalStatus Status { get; set; }
            = RentalStatus.PickedUp;

        public DateTimeOffset PickedUpAtUtc { get; set; }

        public DateTimeOffset? ReturnedAtUtc { get; set; }

        public DateTimeOffset LastChangedAtUtc { get; set; }

        [Required]
        [StringLength(450)]
        public string PickedUpByUserId { get; set; } = string.Empty;

        [Required]
        [StringLength(256)]
        public string PickedUpByName { get; set; } = string.Empty;

        // Prevent duplicate pickup submissions.
        public Guid PickupOperationId { get; set; }

        [Required]
        [StringLength(64)]
        public string PickupRequestHash { get; set; } = string.Empty;

        // Detect conflicting updates.
        [Timestamp]
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public ICollection<RentalItem> Items { get; set; }
            = new List<RentalItem>();
    }
}