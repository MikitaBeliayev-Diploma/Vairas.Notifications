namespace Vairas.Notifications.Business.Interfaces;

/// <summary>
/// The delivery work of all schools. The queue holds only identifiers and times, no text and no address, so it is
/// read around row-level security with the database role of the workers.
/// </summary>
public interface IWorkQueueRepository
{
    /// <summary>The notifications that are due, the longest waiting first.</summary>
    Task<IReadOnlyList<WorkItem>> ListDueAsync(int limit, CancellationToken ct);
    Task<DeliveryStats> GetStatsAsync(CancellationToken ct);

    /// <summary>Makes the worker look at the notification again only after the given number of seconds.</summary>
    Task DeferAsync(WorkItem item, int seconds, CancellationToken ct);
}
