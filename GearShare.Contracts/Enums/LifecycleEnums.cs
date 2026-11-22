namespace GearShare.Contracts;

public enum PaymentOutcome
{
    Succeeded,
    Failed
}

public enum BookingStatus
{
    AwaitingPayment,
    Paid,
    Cancelled,
    Expired
}

public enum RentalStatus
{
    NotPickedUp,
    PickedUp,
    PartiallyReturned,
    Returned
}
