using GearShare.Admin.Models;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Data
{
    public static class RentalReturnConfiguration
    {
        public static void ConfigureRentalReturns(
            this ModelBuilder builder)
        {
            builder.Entity<RentalReturn>(entity =>
            {
                entity.HasIndex(record => record.OperationId)
                    .IsUnique();

                entity.HasIndex(record => new
                {
                    record.RentalId,
                    record.ReturnedAtUtc
                });

                entity.HasOne(record => record.Rental)
                    .WithMany()
                    .HasForeignKey(record => record.RentalId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasMany(record => record.Items)
                    .WithOne(item => item.RentalReturn)
                    .HasForeignKey(item => item.RentalReturnId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<RentalReturnItem>(entity =>
            {
                // One line for each equipment item in a return event.
                entity.HasIndex(item => new
                {
                    item.RentalReturnId,
                    item.RentalItemId
                }).IsUnique();

                entity.HasOne(item => item.RentalItem)
                    .WithMany()
                    .HasForeignKey(item => item.RentalItemId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.ToTable("RentalReturnItems", table =>
                {
                    table.HasCheckConstraint(
                        "CK_RentalReturnItems_ReturnedQuantity",
                        "[ReturnedQuantity] BETWEEN 1 AND 100000");

                    table.HasCheckConstraint(
                        "CK_RentalReturnItems_DamagedQuantity",
                        "[DamagedQuantity] >= 0 AND " +
                        "[DamagedQuantity] <= [ReturnedQuantity]");

                    table.HasCheckConstraint(
                        "CK_RentalReturnItems_DamageNotes",
                        "[DamagedQuantity] = 0 OR " +
                        "([InspectionNotes] IS NOT NULL AND " +
                        "LEN(LTRIM(RTRIM([InspectionNotes]))) > 0)");
                });
            });
        }
    }
}