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

        public DbSet<EquipmentMaintenance> EquipmentMaintenances
            => Set<EquipmentMaintenance>();

        public DbSet<Reservation> Reservations
            => Set<Reservation>();

        public DbSet<ReservationItem> ReservationItems
            => Set<ReservationItem>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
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

            builder.Entity<EquipmentMaintenance>(entity =>
            {
                entity.HasIndex(maintenance => new
                {
                    maintenance.EquipmentId,
                    maintenance.StartDate,
                    maintenance.EndDate
                });

                entity.Property(maintenance => maintenance.Reason)
                    .HasMaxLength(1000)
                    .IsRequired();

                entity.HasOne(maintenance => maintenance.Equipment)
                    .WithMany()
                    .HasForeignKey(maintenance => maintenance.EquipmentId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.ToTable("EquipmentMaintenances", table =>
                {
                    table.HasCheckConstraint(
                        "CK_EquipmentMaintenances_Quantity",
                        "[Quantity] > 0");

                    table.HasCheckConstraint(
                        "CK_EquipmentMaintenances_Dates",
                        "[EndDate] > [StartDate]");
                });
            });

            builder.Entity<Reservation>(entity =>
            {
                entity.HasIndex(reservation => new
                {
                    reservation.Status,
                    reservation.StartDate,
                    reservation.EndDate
                });

                entity.HasIndex(reservation => reservation.CustomerId);

                entity.Property(reservation => reservation.Status)
                    .HasConversion<string>()
                    .HasMaxLength(20);

                entity.Property(reservation => reservation.Currency)
                    .HasMaxLength(3)
                    .IsRequired();

                entity.Property(reservation => reservation.ApprovedTotal)
                    .HasPrecision(18, 2);

                entity.Property(reservation => reservation.RowVersion)
                    .IsRowVersion();

                entity.HasMany(reservation => reservation.Items)
                    .WithOne(item => item.Reservation)
                    .HasForeignKey(item => item.ReservationId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.ToTable("Reservations", table =>
                {
                    table.HasCheckConstraint(
                        "CK_Reservations_Dates",
                        "[EndDate] > [StartDate]");

                    table.HasCheckConstraint(
                        "CK_Reservations_Status",
                        "[Status] IN ('Requested', 'Approved', 'Rejected', 'Cancelled')");

                    table.HasCheckConstraint(
                        "CK_Reservations_Currency",
                        "[Currency] = 'USD'");

                    table.HasCheckConstraint(
                        "CK_Reservations_ApprovedTotal",
                        "[ApprovedTotal] IS NULL OR [ApprovedTotal] >= 0");

                    table.HasCheckConstraint(
                        "CK_Reservations_Approval",
                        "[Status] <> 'Approved' OR " +
                        "([ApprovedTotal] IS NOT NULL AND " +
                        "[ReviewedAtUtc] IS NOT NULL)");
                });
            });

            builder.Entity<ReservationItem>(entity =>
            {
                // One equipment line per reservation.
                entity.HasIndex(item => new
                {
                    item.ReservationId,
                    item.EquipmentId
                }).IsUnique();

                entity.HasIndex(item => item.EquipmentId);

                entity.Property(item => item.ApprovedDailyPrice)
                    .HasPrecision(18, 2);

                entity.HasOne(item => item.Equipment)
                    .WithMany()
                    .HasForeignKey(item => item.EquipmentId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.ToTable("ReservationItems", table =>
                {
                    table.HasCheckConstraint(
                        "CK_ReservationItems_Quantity",
                        "[Quantity] BETWEEN 1 AND 100000");

                    table.HasCheckConstraint(
                        "CK_ReservationItems_ApprovedDailyPrice",
                        "[ApprovedDailyPrice] IS NULL OR " +
                        "[ApprovedDailyPrice] > 0");
                });
            });
        }
    }
}