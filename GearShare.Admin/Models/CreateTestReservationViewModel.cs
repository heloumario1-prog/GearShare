using System.ComponentModel.DataAnnotations;

namespace GearShare.Admin.Models
{
    public class CreateTestReservationViewModel : IValidatableObject
    {
        [Required]
        [StringLength(150)]
        [Display(Name = "Customer name")]
        public string CustomerName { get; set; } = "Test Customer";

        [Required]
        [EmailAddress]
        [StringLength(256)]
        [Display(Name = "Customer email")]
        public string CustomerEmail { get; set; } =
            "customer@gearshare.test";

        [Display(Name = "Equipment")]
        public Guid EquipmentId { get; set; }

        [Range(1, 100000)]
        public int Quantity { get; set; } = 1;

        [DataType(DataType.Date)]
        [Display(Name = "Start date")]
        public DateOnly StartDate { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Return date")]
        public DateOnly EndDate { get; set; }

        [StringLength(2000)]
        [Display(Name = "Customer notes")]
        public string? CustomerNotes { get; set; }

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);

            if (EquipmentId == Guid.Empty)
            {
                yield return new ValidationResult(
                    "Select equipment.",
                    new[] { nameof(EquipmentId) });
            }

            if (StartDate < today)
            {
                yield return new ValidationResult(
                    "Select today or a future date.",
                    new[] { nameof(StartDate) });
            }

            var days = EndDate.DayNumber - StartDate.DayNumber;

            if (days < 1 || days > 365)
            {
                yield return new ValidationResult(
                    "The rental period must be between 1 and 365 days.",
                    new[] { nameof(EndDate) });
            }
        }
    }
}