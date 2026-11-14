using GearShare.Admin.Data;
using GearShare.Admin.Models;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Services
{
    public class EquipmentAvailabilityService
    {
        private readonly ApplicationDbContext _context;

        public EquipmentAvailabilityService(
            ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<EquipmentAvailabilityResult> GetAsync(
            Guid equipmentId,
            DateOnly startDate,
            DateOnly endDate,
            Guid? excludedReservationId = null,
            CancellationToken cancellationToken = default)
        {
            if (startDate == default || endDate <= startDate)
            {
                throw new ArgumentException(
                    "The end date must be after a valid start date.");
            }

            var equipment = await _context.Equipment
                .AsNoTracking()
                .Where(e => e.Id == equipmentId)
                .Select(e => new
                {
                    e.Id,
                    e.TotalQuantity,
                    e.IsActive,
                    CategoryIsActive =
                        e.Category != null && e.Category.IsActive
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (equipment == null)
            {
                return new EquipmentAvailabilityResult
                {
                    EquipmentId = equipmentId,
                    Exists = false,
                    CanBeReserved = false,
                    Message = "Equipment no longer exists."
                };
            }

            var maintenance = await _context.EquipmentMaintenances
                .AsNoTracking()
                .Where(m =>
                    m.EquipmentId == equipmentId &&
                    !m.IsCancelled &&
                    m.StartDate < endDate &&
                    m.EndDate > startDate)
                .Select(m => new
                {
                    m.StartDate,
                    m.EndDate,
                    m.Quantity
                })
                .ToListAsync(cancellationToken);

            var reservations = await _context.ReservationItems
                .AsNoTracking()
                .Where(item =>
                    item.EquipmentId == equipmentId &&
                    item.Reservation != null &&
                    item.Reservation.Status ==
                        ReservationStatus.Approved &&
                    item.Reservation.StartDate < endDate &&
                    item.Reservation.EndDate > startDate &&
                    (!excludedReservationId.HasValue ||
                     item.ReservationId !=
                         excludedReservationId.Value))
                .Select(item => new
                {
                    item.Reservation!.StartDate,
                    item.Reservation!.EndDate,
                    item.Quantity
                })
                .ToListAsync(cancellationToken);

            var changes = new SortedDictionary<DateOnly, long>();

            foreach (var record in maintenance)
            {
                AddPeriod(
                    changes,
                    record.StartDate,
                    record.EndDate,
                    record.Quantity,
                    startDate,
                    endDate);
            }

            foreach (var record in reservations)
            {
                AddPeriod(
                    changes,
                    record.StartDate,
                    record.EndDate,
                    record.Quantity,
                    startDate,
                    endDate);
            }

            long current = 0;
            long peak = 0;

            foreach (var change in changes.Values)
            {
                current += change;
                peak = Math.Max(peak, current);
            }

            var available = (int)Math.Clamp(
                (long)equipment.TotalQuantity - peak,
                0L,
                equipment.TotalQuantity);

            var isOffered =
                equipment.IsActive && equipment.CategoryIsActive;

            string? message = null;

            if (!equipment.IsActive)
            {
                message = "This equipment is inactive.";
            }
            else if (!equipment.CategoryIsActive)
            {
                message = "This equipment's category is inactive.";
            }
            else if (available == 0)
            {
                message =
                    "No units are available for the entire selected period.";
            }

            return new EquipmentAvailabilityResult
            {
                EquipmentId = equipment.Id,
                Exists = true,
                CanBeReserved = isOffered && available > 0,
                TotalQuantity = equipment.TotalQuantity,
                PeakUnavailableQuantity = peak,
                AvailableQuantity = isOffered ? available : 0,
                Message = message
            };
        }

        private static void AddPeriod(
            SortedDictionary<DateOnly, long> changes,
            DateOnly periodStart,
            DateOnly periodEnd,
            int quantity,
            DateOnly windowStart,
            DateOnly windowEnd)
        {
            var start = periodStart < windowStart
                ? windowStart
                : periodStart;

            var end = periodEnd > windowEnd
                ? windowEnd
                : periodEnd;

            if (start >= end)
            {
                return;
            }

            changes[start] =
                changes.GetValueOrDefault(start) + quantity;

            changes[end] =
                changes.GetValueOrDefault(end) - quantity;
        }
    }
}