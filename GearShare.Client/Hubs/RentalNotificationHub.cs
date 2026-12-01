using GearShare.Client.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace GearShare.Client.Hubs;

// Identity's NameIdentifier claim is SignalR's default user identifier.
// No client-callable subscription method: customers cannot join another user's channel.
[Authorize(Roles = CustomerRoles.Customer)]
public sealed class RentalNotificationHub : Hub
{
}
