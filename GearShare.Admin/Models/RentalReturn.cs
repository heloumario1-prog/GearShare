using System.ComponentModel.DataAnnotations;

namespace GearShare.Admin.Models
{
    public class RentalReturn
    {
        public Guid Id { get; set; }

        public Guid RentalId { get; set; }

        public Rental? Rental { get; set; }

        public DateTimeOffset ReturnedAtUtc { get; set; }

        [Required]
        [StringLength(450)]
        public string ReceivedByUserId { get; set; } = string.Empty;

        [Required]
        [StringLength(256)]
        public string ReceivedByName { get; set; } = string.Empty;

        // Identifies one submission and prevents duplicate effects.
        public Guid OperationId { get; set; }

        [Required]
        [StringLength(64)]
        public string RequestHash { get; set; } = string.Empty;

        public ICollection<RentalReturnItem> Items { get; set; }
            = new List<RentalReturnItem>();
    }
}