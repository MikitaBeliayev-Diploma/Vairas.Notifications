namespace Vairas.Notifications.Business.Interfaces;

/// <summary>Asks Scheduling or Learning Tracking for the current state of a lesson or an assessment.</summary>
public interface ISourceFactClient
{
    /// <summary>The current state of the source, or null when its owner says it does not exist.</summary>
    Task<SourceFact?> FindSourceAsync(string producer, Guid schoolId, Guid sourceId, CancellationToken ct);
}
