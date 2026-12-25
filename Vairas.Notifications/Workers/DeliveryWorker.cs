namespace Vairas.Notifications.Workers;

/// <summary>Delivers the notifications that are due and reports how much work is waiting.</summary>
public sealed class DeliveryWorker(IServiceScopeFactory scopes, DeliveryOptions options, ILogger<DeliveryWorker> logger)
    : BackgroundService
{
    /// <summary>How many notifications one iteration takes from the queue.</summary>
    private const int BatchSize = 50;

    /// <summary>A notification whose delivery failed unexpectedly is tried again after this many seconds.</summary>
    private const int DeferralSeconds = 30;

    private long pending;
    private long unknown;
    private double oldestAgeSeconds;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            return;
        }

        _ = NotificationTelemetry.Meter.CreateObservableGauge(TelemetryConstants.PendingGauge, () =>
            Interlocked.Read(ref pending)
        );
        _ = NotificationTelemetry.Meter.CreateObservableGauge(TelemetryConstants.DeliveryUnknownGauge, () =>
            Interlocked.Read(ref unknown)
        );
        _ = NotificationTelemetry.Meter.CreateObservableGauge(TelemetryConstants.OldestAgeGauge, () =>
            Volatile.Read(ref oldestAgeSeconds)
        );
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunIterationAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(e, "Notification worker unavailable");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(options.PollSeconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task RunIterationAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var workQueue = scope.ServiceProvider.GetRequiredService<IWorkQueueRepository>();
        var stats = await workQueue.GetStatsAsync(ct);
        Interlocked.Exchange(ref pending, stats.Pending);
        Interlocked.Exchange(ref unknown, stats.Unknown);
        Volatile.Write(ref oldestAgeSeconds, stats.OldestAgeSeconds);
        logger.LogInformation(
            "Notification backlog: {Pending} pending; {Unknown} unknown; {OverdueSeconds} overdue seconds",
            stats.Pending,
            stats.Unknown,
            stats.OldestAgeSeconds
        );
        foreach (var item in await workQueue.ListDueAsync(BatchSize, ct))
        {
            await ProcessAsync(item, workQueue, ct);
        }
    }

    /// <summary>
    /// Delivers one notification in a scope of its own. A failure puts the notification back for a later try, so
    /// the other notifications are not held up.
    /// </summary>
    private async Task ProcessAsync(WorkItem item, IWorkQueueRepository workQueue, CancellationToken ct)
    {
        using var activity = NotificationTelemetry.Activity.StartActivity(TelemetryConstants.ProcessActivity);
        activity?.SetTag(TelemetryConstants.NotificationIdTag, item.NotificationId);
        try
        {
            using var scope = scopes.CreateScope();
            var status = await scope.ServiceProvider.GetRequiredService<IDeliveryProcessor>().ProcessAsync(item, ct);
            NotificationTelemetry.Processed.Add(1);
            if (status is NotificationStatus.Failed or NotificationStatus.DeliveryUnknown)
            {
                logger.LogWarning(
                    "Notification requires investigation: {NotificationId}; status {DeliveryStatus}",
                    item.NotificationId,
                    status
                );
            }
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            NotificationTelemetry.Errors.Add(1);
            logger.LogWarning(e, "Notification work deferred: {NotificationId}", item.NotificationId);
            await workQueue.DeferAsync(item, DeferralSeconds, ct);
        }
    }
}
