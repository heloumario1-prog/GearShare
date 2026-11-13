using System.ComponentModel.DataAnnotations;

namespace GearShare.Admin.Models
{
    public class EquipmentCategory
    {
        public Guid Id { get; set; }

        [Required]
        [StringLength(100)]
        public string Name { get; set; } = string.Empty;

        [StringLength(1000)]
        [DataType(DataType.MultilineText)]
        public string? Description { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;

        public ICollection<Equipment> EquipmentItems { get; set; }
            = new List<Equipment>();
    }
}