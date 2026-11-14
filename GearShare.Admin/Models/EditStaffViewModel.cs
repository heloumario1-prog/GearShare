using System.ComponentModel.DataAnnotations;

namespace GearShare.Admin.Models
{
    public class EditStaffViewModel
    {
        [Required]
        public string Id { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [StringLength(256)]
        public string Email { get; set; } = string.Empty;
    }
}