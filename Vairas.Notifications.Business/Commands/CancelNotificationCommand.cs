namespace Vairas.Notifications.Business.Commands;

/// <summary>Cancels a notification that is still waiting, at the expected revision.</summary>
public sealed record CancelNotificationCommand
{
    public required Guid SchoolId { get; init; }
    public required Guid NotificationId { get; init; }
    public required Guid OperationId { get; init; }
    public required long ExpectedRevision { get; init; }
}
