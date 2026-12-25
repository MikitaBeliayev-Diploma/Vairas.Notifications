namespace Vairas.Notifications.Business.Models;

/// <summary>A message of Scheduling or Learning Tracking: its envelope and its payload as JSON text.</summary>
public sealed record SourceMessage(
    Guid EventId,
    string EventType,
    int EventVersion,
    string Producer,
    Guid SchoolId,
    Guid SourceId,
    long SourceRevision,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    string Payload
);
