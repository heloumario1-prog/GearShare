using GearShare.Admin.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Data
{
    public class ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options)
        : IdentityDbContext(options)
    {
        public DbSet<EquipmentCategory> EquipmentCategories
            => Set<EquipmentCategory>();

        public DbSet<Equipment> Equipment
            => Set<Equipment>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            // Preserve Identity's table configuration.
            base.OnModelCreating(builder);

            builder.Entity<EquipmentCategory>(entity =>
            {
                entity.HasIndex(category => category.Name)
                    .IsUnique();
            });

            builder.Entity<Equipment>(entity =>
            {
                entity.HasIndex(equipment => equipment.SKU)
                    .IsUnique();

                entity.Property(equipment => equipment.DailyPrice)
                    .HasPrecision(18, 2);

                entity.Property(equipment => equipment.Currency)
                    .HasMaxLength(3);

                entity.HasOne(equipment => equipment.Category)
                    .WithMany(category => category.EquipmentItems)
                    .HasForeignKey(equipment => equipment.CategoryId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
        }
    }
}