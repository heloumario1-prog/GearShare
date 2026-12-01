using GearShare.Admin.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using GearShare.Admin.Models.Messaging;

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

        public DbSet<Rental> Rentals
            => Set<Rental>();

        public DbSet<RentalItem> RentalItems
            => Set<RentalItem>();

        public DbSet<RentalReturn> RentalReturns
            => Set<RentalReturn>();

        public DbSet<RentalReturnItem> RentalReturnItems
            => Set<RentalReturnItem>();

        public DbSet<RentalOffer> RentalOffers
    => Set<RentalOffer>();
        public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

        public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
        public DbSet<BookingPaymentRecord> BookingPaymentRecords => Set<BookingPaymentRecord>();

        public DbSet<StaffNotification> Notifications => Set<StaffNotification>();
        public DbSet<StaffNotificationRead> NotificationReads => Set<StaffNotificationRead>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            // Preserve Identity's configuration.
            base.OnModelCreating(builder);
            builder.Entity<StaffNotification>(e =>
            {
                e.HasKey(x => x.Id);
                e.Property(x => x.Id).ValueGeneratedNever();
                e.Property(x => x.Title).HasMaxLength(160).IsRequired();
                e.HasIndex(x => x.CreatedAtUtc);
            });
            builder.Entity<StaffNotificationRead>(e =>
            {
                e.HasKey(x => new { x.NotificationId, x.UserId });
                e.Property(x => x.UserId).HasMaxLength(450);
                e.HasOne<StaffNotification>().WithMany().HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Cascade);
            });
            builder.Entity<InboxMessage>(entity =>
            {
                entity.HasKey(message => message.MessageId);

                entity.Property(message => message.MessageId)
                    .ValueGeneratedNever();

                entity.Property(message => message.MessageType)
                    .HasMaxLength(200)
                    .IsRequired();
            });

            builder.Entity<BookingPaymentRecord>(entity =>
            {
                entity.HasIndex(payment => new { payment.BookingId, payment.PaymentAttemptId }).IsUnique();
                entity.HasIndex(payment => payment.RequiresReconciliation);
                entity.Property(payment => payment.Amount).HasPrecision(18, 2);
                entity.Property(payment => payment.Currency).HasMaxLength(3).IsRequired();
                entity.Property(payment => payment.ReconciliationReason).HasMaxLength(500);
                entity.HasOne<Reservation>().WithMany().HasForeignKey(payment => payment.BookingId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<OutboxMessage>(entity =>
            {
                entity.HasKey(message => message.MessageId);

                entity.Property(message => message.MessageId)
                    .ValueGeneratedNever();

                entity.Property(message => message.MessageType)
                    .HasMaxLength(200)
                    .IsRequired();

                entity.Property(message => message.Exchange)
                    .HasMaxLength(200)
                    .IsRequired();

                entity.Property(message => message.RoutingKey)
                    .HasMaxLength(200)
                    .IsRequired();

                entity.Property(message => message.PayloadJson)
                    .IsRequired();

                entity.Property(message => message.LastError)
                    .HasMaxLength(2000);

                entity.HasIndex(message => new
                {
                    message.PublishedAtUtc,
                    message.NextAttemptAtUtc
                });
            });

            // Configure return events and their equipment lines.
            builder.ConfigureRentalReturns();

            builder.Entity<EquipmentCategory>(entity =>
            {
                entity.HasIndex(category => category.Name)
                    .IsUnique();

                entity.Property(category => category.Revision)
                    .HasDefaultValue(1L)
                    .IsConcurrencyToken();

                entity.Property(category => category.UpdatedAtUtc)
                    .HasDefaultValueSql("SYSUTCDATETIME()");
            });

            builder.Entity<Equipment>(entity =>
            {
                entity.HasIndex(equipment => equipment.SKU)
                    .IsUnique();

                entity.Property(equipment => equipment.DailyPrice)
                    .HasPrecision(18, 2);

                entity.Property(equipment => equipment.Currency)
                    .HasMaxLength(3);

                entity.Property(equipment => equipment.Revision)
                    .HasDefaultValue(1L)
                    .IsConcurrencyToken();

                entity.Property(equipment => equipment.UpdatedAtUtc)
                    .HasDefaultValueSql("SYSUTCDATETIME()");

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
                entity.HasOne(reservation => reservation.AcceptedOffer)
    .WithOne()
    .HasForeignKey<Reservation>(reservation => reservation.AcceptedOfferId)
    .OnDelete(DeleteBehavior.Restrict);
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

            builder.Entity<Rental>(entity =>
            {
                entity.HasIndex(rental => rental.ReservationId)
                    .IsUnique();

                entity.HasIndex(rental => rental.PickupOperationId)
                    .IsUnique();

                entity.HasIndex(rental => rental.Status);

                entity.Property(rental => rental.Status)
                    .HasConversion<string>()
                    .HasMaxLength(20);

                entity.Property(rental => rental.RowVersion)
                    .IsRowVersion();

                entity.HasOne(rental => rental.Reservation)
                    .WithOne()
                    .HasForeignKey<Rental>(rental => rental.ReservationId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasMany(rental => rental.Items)
                    .WithOne(item => item.Rental)
                    .HasForeignKey(item => item.RentalId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.ToTable("Rentals", table =>
                {
                    table.HasCheckConstraint(
                        "CK_Rentals_Status",
                        "[Status] IN ('PickedUp', 'PartiallyReturned', 'Returned')");

                    table.HasCheckConstraint(
                        "CK_Rentals_ReturnedAt",
                        "([Status] = 'Returned' AND " +
                        "[ReturnedAtUtc] IS NOT NULL AND " +
                        "[ReturnedAtUtc] >= [PickedUpAtUtc]) OR " +
                        "([Status] <> 'Returned' AND " +
                        "[ReturnedAtUtc] IS NULL)");

                    table.HasCheckConstraint(
                        "CK_Rentals_LastChanged",
                        "[LastChangedAtUtc] >= [PickedUpAtUtc]");
                });
            });

            builder.Entity<RentalItem>(entity =>
            {
                entity.HasIndex(item => item.ReservationItemId)
                    .IsUnique();

                entity.HasOne(item => item.ReservationItem)
                    .WithMany()
                    .HasForeignKey(item => item.ReservationItemId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.ToTable("RentalItems", table =>
                {
                    table.HasCheckConstraint(
                        "CK_RentalItems_PickedUpQuantity",
                        "[PickedUpQuantity] BETWEEN 1 AND 100000");

                    table.HasCheckConstraint(
                        "CK_RentalItems_ReturnedQuantity",
                        "[ReturnedQuantity] >= 0 AND " +
                        "[ReturnedQuantity] <= [PickedUpQuantity]");

                    table.HasCheckConstraint(
                        "CK_RentalItems_DamagedQuantity",
                        "[DamagedQuantity] >= 0 AND " +
                        "[DamagedQuantity] <= [ReturnedQuantity]");
                });
            });
        }
    }
}
