using GearShare.Client.Data;
using GearShare.Client.Services.Messaging;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GearShare.Client.Services;

/// <summary>Reports whether the Client database accepts connections.</summary>
public sealed class DatabaseHealthCheck(ApplicationDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy("Database reachable.")
                : HealthCheckResult.Unhealthy("Database unreachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database unreachable.", ex);
        }
    }
}

/// <summary>
/// Reports the broker connection. A lost connection is Degraded, not
/// Unhealthy: the Outbox keeps messages until RabbitMQ is back, so the
/// site itself keeps working.
/// </summary>
public sealed class RabbitMqHealthCheck(RabbitMqConnectionManager connections) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(connections.CurrentConnection is { IsOpen: true }
            ? HealthCheckResult.Healthy("RabbitMQ connected.")
            : HealthCheckResult.Degraded("RabbitMQ disconnected; Outbox is holding messages."));
}
