namespace GearShare.Admin.Models
{
    public class AdminDashboardViewModel
    {
        public int EquipmentCount { get; set; }
        public int ActiveEquipmentCount { get; set; }
        public int InactiveEquipmentCount { get; set; }

        public long TotalUnitsOwned { get; set; }

        public int CategoryCount { get; set; }
        public int ActiveCategoryCount { get; set; }

        public int ZeroStockEquipmentCount { get; set; }

        public List<Equipment> EquipmentPreview { get; set; } = new();

        // Rental activity: new customer requests appear here live (SignalR).
        public int PendingReviewCount { get; set; }
        public int AwaitingPaymentCount { get; set; }
        public int ActiveRentalCount { get; set; }
        public int OpenCancellationRequestCount { get; set; }
        public List<Reservation> LatestReservations { get; set; } = new();
    }
}