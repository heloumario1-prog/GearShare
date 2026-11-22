
using System.ComponentModel.DataAnnotations;

namespace GearShare.Client.Models;

public class Equipment
{
    public Guid Id { get; set; }

    [Required]
    [StringLength(50)]
    public string Sku { get; set; } = string.Empty;

    [Required]
    [StringLength(150)]
    public string Name { get; set; } = string.Empty;

    [StringLength(2000)]
    public string? Description { get; set; }

    public Guid CategoryId { get; set; }

    public EquipmentCategory Category { get; set; } = null!;

    [Range(typeof(decimal), "0.01", "99999999.99")]
    public decimal DailyPrice { get; set; }

    [Required]
    [StringLength(3, MinimumLength = 3)]
    public string Currency { get; set; } = "USD";

    [StringLength(2048)]
    public string? ImageUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public long Revision { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public DateTime? LastSyncedAtUtc { get; set; }
}
