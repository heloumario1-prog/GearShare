
using System.ComponentModel.DataAnnotations;

namespace GearShare.Client.Models;

public class EquipmentCategory
{
    public Guid Id { get; set; }

    [Required]
    [StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [StringLength(1000)]
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public long Revision { get; set; }
    public DateTime UpdatedAtUtc { get; set; }


    public ICollection<Equipment> Equipments { get; set; }
        = new List<Equipment>();
}
