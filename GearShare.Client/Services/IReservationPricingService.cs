
using GearShare.Client.Models;
using GearShare.Client.ViewModels;

namespace GearShare.Client.Services;

public interface IReservationPricingService
{
    RentalQuote CalculateQuote(
        Equipment equipment,
        DateOnly startDate,
        DateOnly endDate,
        int quantity);
}
