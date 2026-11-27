using System.ComponentModel.DataAnnotations;

namespace GearShare.Admin.Models
{
    public class Equipment
    {
        public Guid Id { get; set; }

        [Required]
        [StringLength(50)]
        [Display(Name = "SKU")]
        [RegularExpression(
            @"^[A-Za-z0-9_-]+$",
            ErrorMessage = "SKU can contain letters, numbers, hyphens and underscores.")]
        public string SKU { get; set; } = string.Empty;

        [Required]
        [StringLength(150)]
        public string Name { get; set; } = string.Empty;

        [StringLength(2000)]
        [DataType(DataType.MultilineText)]
        public string? Description { get; set; }

        [Required]
        [Display(Name = "Category")]
        public Guid CategoryId { get; set; }

        public EquipmentCategory? Category { get; set; }

        [Display(Name = "Daily price")]
        [Range(
            typeof(decimal),
            "0.01",
            "999999.99",
            ErrorMessage = "Daily price must be between 0.01 and 999999.99.")]
        public decimal DailyPrice { get; set; }

        [Required]
        [RegularExpression(
            "^USD$",
            ErrorMessage = "The supported currency is USD.")]
        public string Currency { get; set; } = "USD";

        [Display(Name = "Image URL")]
        [StringLength(2048)]
        [Url]
        public string? ImageUrl { get; set; }

        [Display(Name = "Total quantity")]
        [Range(0, 100000)]
        public int TotalQuantity { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;

        [ConcurrencyCheck]
        public long Revision { get; set; } = 1;

        public DateTimeOffset UpdatedAtUtc { get; set; }
            = DateTimeOffset.UtcNow;
    }
}