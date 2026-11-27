namespace GearShare.Admin.Models
{
    public class StaffAccountViewModel
    {
        public string Id { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public bool EmailConfirmed { get; set; }
        public bool IsDisabled { get; set; }
    }
}