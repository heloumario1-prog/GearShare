namespace GearShare.Client.ViewModels;

public record RentalQuote(
    Guid EquipmentId,
    DateOnly StartDate,
    DateOnly EndDate,
    int Quantity,
    int RentalDays,
    decimal DailyRate,
    string Currency,
    decimal EstimatedTotal
);
