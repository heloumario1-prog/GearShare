using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
namespace GearShare.Admin.Hubs;
[Authorize(Roles = "Admin,Staff")]
public sealed class StaffNotificationHub : Hub { }
