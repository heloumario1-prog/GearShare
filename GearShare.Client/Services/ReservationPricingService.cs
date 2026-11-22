
using System.ComponentModel.DataAnnotations;
using GearShare.Client.Models;
using GearShare.Client.ViewModels;

namespace GearShare.Client.Services;

public class ReservationPricingService
    : IReservationPricingService
{
    public RentalQuote CalculateQuote(
        Equipment equipment,
        DateOnly startDate,
        DateOnly endDate,
        int quantity)
    {
        ArgumentNullException.ThrowIfNull(equipment);

        if (!equipment.IsActive)
        {
            throw new ValidationException(
                "This equipment is not available for new requests.");
        }

        if (quantity < 1)
        {
            throw new ValidationException(
                "Quantity must be at least 1.");
        }

        if (startDate == default || endDate == default)
        {
            throw new ValidationException(
                "Please select valid rental dates.");
        }

        if (endDate <= startDate)
        {
            throw new ValidationException(
                "End date must be later than start date.");
        }

        if (equipment.DailyPrice <= 0)
        {
            throw new ValidationException(
                "Equipment rental price is invalid.");
        }

        if (string.IsNullOrWhiteSpace(equipment.Currency)
            || equipment.Currency.Length != 3
            || !equipment.Currency.All(
                c => c >= 'A' && c <= 'Z'))
        {
            throw new ValidationException(
                "Equipment currency is invalid.");
        }

        int rentalDays =
            endDate.DayNumber - startDate.DayNumber;

        decimal total;

        try
        {
            total = checked(
                equipment.DailyPrice * quantity * rentalDays);
        }
        catch (OverflowException)
        {
            throw new ValidationException(
                "Rental total is too large.");
        }

        if (total > 99999999.99m)
        {
            throw new ValidationException(
                "Rental total exceeds the supported limit.");
        }

        return new RentalQuote(
            equipment.Id,
            startDate,
            endDate,
            quantity,
            rentalDays,
            equipment.DailyPrice,
            equipment.Currency,
            total
        );
    }
}
