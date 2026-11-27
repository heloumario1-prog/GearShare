using GearShare.Admin.Data;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Services;

public sealed record SupplierAvailability(
    int AvailableQuantity,
    decimal? DailyRate,
    string? UnavailableReason);

public sealed class SimulatedSupplierAdapter(
    EquipmentAvailabilityService availabilityService,
    ApplicationDbContext context)
{
    public async Task<SupplierAvailability> GetAvailabilityAsync(
        Guid equipmentId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken cancellationToken = default)
    {
        var availability = await availabilityService.GetAsync(
            equipmentId,
            startDate,
            endDate,
            cancellationToken: cancellationToken);

        if (!availability.CanBeReserved)
        {
            return new SupplierAvailability(
                0,
                null,
                availability.Message ?? "Equipment is unavailable.");
        }

        var pricing = await context.Equipment
            .AsNoTracking()
            .Where(equipment => equipment.Id == equipmentId)
            .Select(equipment => new
            {
                equipment.DailyPrice,
                equipment.Currency
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (pricing is null ||
            pricing.DailyPrice <= 0 ||
            pricing.Currency != ContractRules.Currency)
        {
            return new SupplierAvailability(
                0,
                null,
                "No valid USD rate is available for this equipment.");
        }

        return new SupplierAvailability(
            availability.AvailableQuantity,
            pricing.DailyPrice,
            null);
    }
}