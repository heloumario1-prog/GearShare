using System.ComponentModel.DataAnnotations;

namespace GearShare.Admin.Models
{
    public class EquipmentMaintenance : IValidatableObject
    {
        public Guid Id { get; set; }

        [Display(Name = "Equipment")]
        public Guid EquipmentId { get; set; }

        public Equipment? Equipment { get; set; }

        [Range(1, 100000)]
        [Display(Name = "Units affected")]
        public int Quantity { get; set; } = 1;

        [DataType(DataType.Date)]
        [Display(Name = "Start date")]
        public DateOnly StartDate { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Return-to-service date")]
        public DateOnly EndDate { get; set; }

        [Required]
        [StringLength(1000)]
        [DataType(DataType.MultilineText)]
        public string Reason { get; set; } = string.Empty;

        public bool IsCancelled { get; set; }

        public DateTimeOffset CreatedAtUtc { get; set; }

        public DateTimeOffset? CancelledAtUtc { get; set; }

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            if (EquipmentId == Guid.Empty)
            {
                yield return new ValidationResult(
                    "Select equipment.",
                    new[] { nameof(EquipmentId) });
            }

            if (StartDate == default)
            {
                yield return new ValidationResult(
                    "Select a start date.",
                    new[] { nameof(StartDate) });
            }

            if (EndDate == default || EndDate <= StartDate)
            {
                yield return new ValidationResult(
                    "The return-to-service date must be after the start date.",
                    new[] { nameof(EndDate) });
            }
        }
    }
}