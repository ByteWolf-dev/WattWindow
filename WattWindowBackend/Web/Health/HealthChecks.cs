using Domain;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Web.MQTT;

namespace Web.Health;

public sealed class PostgresHealthCheck(WattWindowDbContext context) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext healthContext,
        CancellationToken cancellationToken = default)
    {
        return await context.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("PostgreSQL is not reachable.");
    }
}

/// <summary>Reports the state MqttWorker keeps up; it does not connect by itself.</summary>
public sealed class MqttHealthCheck(MqttService mqtt) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext healthContext,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(mqtt.IsReady
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("MQTT broker not connected or not subscribed."));
    }
}
