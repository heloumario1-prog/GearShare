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
    }
}