namespace GearShare.Contracts;

public static class ContractRules
{
    public const int SchemaVersion = 1;
    public const string Currency = "USD";
    public const int CategoryDescriptionMaxLength = 1000;
    public const int EquipmentImageUrlMaxLength = 2048;

    // The Admin application uses its own UTC clock when enforcing deadlines.
    public static readonly TimeSpan OfferLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan PaymentWindow = TimeSpan.FromMinutes(30);
}
