using System.ComponentModel.DataAnnotations;

namespace GearShare.Admin.Models
{
    public class CreateStaffViewModel
    {
        [Required, RegularExpression("^(Staff|Manager)$")]
        public string Role { get; set; } = "Staff";
        [Required]
        [EmailAddress]
        [StringLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required]
        [StringLength(128, MinimumLength = 12)]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Password)]
        [Display(Name = "Confirm password")]
        [Compare(nameof(Password),
            ErrorMessage = "The passwords do not match.")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}