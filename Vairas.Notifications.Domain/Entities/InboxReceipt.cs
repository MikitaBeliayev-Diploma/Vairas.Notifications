namespace Vairas.Notifications.Domain.Entities;

/// <summary>
/// The record that a message of another service was handled. A repeated message is recognized by it and changes
/// nothing. The record is never changed.
/// </summary>
public sealed class InboxReceipt
{
    public required Guid SchoolId { get; init; }
    public string Producer { get; init; } = "";
    public required Guid EventId { get; init; }
    public string PayloadHash { get; init; } = "";
    public required Guid SourceId { get; init; }
    public long SourceRevision { get; init; }
    public InboxOutcome Outcome { get; init; }
    public string OutcomeCode { get; init; } = "";
    public DateTimeOffset ReceivedAt { get; init; }
    public DateTimeOffset ProcessedAt { get; init; }
}
