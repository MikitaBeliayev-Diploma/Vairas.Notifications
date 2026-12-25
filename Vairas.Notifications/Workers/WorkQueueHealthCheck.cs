namespace Vairas.Notifications.Workers;

/// <summary>
/// Ready, for a service that runs a worker, also means that the worker can reach its queue with its own database
/// role. A lost grant or a missing table makes the query throw, which the health check service reports as
/// unhealthy. A service without workers never connects with that role and is not checked.
/// </summary>
public sealed class WorkQueueHealthCheck(
    IWorkQueueRepository workQueue,
    DeliveryOptions delivery,
    IOptions<NotificationBusOptions> bus
) : IHealthCheck
{
    private const string WorkersDisabled = "Workers disabled.";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        if (!delivery.Enabled && !bus.Value.Enabled)
        {
            return HealthCheckResult.Healthy(WorkersDisabled);
        }

        await workQueue.GetStatsAsync(ct);
        return HealthCheckResult.Healthy();
    }
}
