
namespace GearShare.Client.Models.Enums;

public enum ReservationStatus
{
    Requested,
    Approved,
    Rejected,
    Cancelled
}

public enum PaymentStatus
{
    Unpaid,
    Paid,
    Failed
}

public enum RentalStatus
{
    NotPickedUp,
    PickedUp,
    Returned
}
