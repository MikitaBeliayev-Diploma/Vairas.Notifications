namespace Vairas.Notifications.Business.Interfaces;

/// <summary>Handles a message of Scheduling or Learning Tracking: prepares and withdraws notifications.</summary>
public interface ISourceEventProcessor
{
    Task ProcessAsync(SourceMessage message, CancellationToken ct);
}
