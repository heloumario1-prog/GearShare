# Client SignalR live rental updates

SignalR is an authenticated browser-to-Client connection at /hubs/rentals.
RabbitMQ remains the only inter-application transport. After an Inbox processor
returns and the broker delivery is acknowledged, the notification service resolves
the customer from the persisted inquiry or booking and sends RentalChanged only
to that Identity user. No business data is sent over the hub. The browser checks
the existing owner-filtered status endpoint and reloads only when state changed;
unsaved form input is preserved.

The browser uses a pinned SignalR 10.0.0 CDN script. If unavailable, existing
HTTP polling continues. Connected clients reconcile every 30 seconds (including
time-based expiry); disconnected clients poll every 4 seconds normally.
Automatic reconnect and a fresh status check recover missed notifications.
This is best-effort UI invalidation, not a durable business event.

## Verification (not executed by the remote editor)
- dotnet build GearShare.slnx
- dotnet test GearShare.Client.Tests/GearShare.Client.Tests.csproj
- Rebuild Client Docker image if using Compose.
- Open inquiry details/history, verify /hubs/rentals/negotiate and WebSocket in DevTools.
- Prepare an offer, approve a booking, record payment, cancel or return equipment;
  verify the owning browser updates promptly and another customer receives no event.
- Disconnect the hub or block the CDN; verify polling still updates.
- Reconnect and verify missed changes are recovered; edit a form and verify input
  survives notification until the user chooses to refresh.
- Anonymous hub connections must be denied. Verify no new migrations are needed.

For an offline demo, vendor the matching SignalR browser library locally before
the presentation. Multi-instance Client deployment would require a SignalR backplane.
