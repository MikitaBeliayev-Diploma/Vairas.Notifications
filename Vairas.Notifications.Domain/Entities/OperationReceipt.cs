namespace Vairas.Notifications.Domain.Entities;

/// <summary>
/// The record of a command that changed a template or a notification: who asked, for what and what was answered.
/// A repeated command gets the saved answer. The record is never changed.
/// </summary>
public sealed class OperationReceipt
{
    public required Guid SchoolId { get; init; }
    public required Guid OperationId { get; init; }
    public required Guid ActorUserId { get; init; }
    public OperationChannel Channel { get; init; } = OperationChannel.Web;
    public string CommandName { get; init; } = "";
    public required Guid TargetId { get; init; }
    public string RequestHash { get; init; } = "";
    public string AuthorityBasis { get; init; } = "";
    public OperationOutcome Outcome { get; init; } = OperationOutcome.Applied;
    public string OutcomeCode { get; init; } = "";
    public long? ResultingRevision { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public string ResponseJson { get; init; } = "";
}
