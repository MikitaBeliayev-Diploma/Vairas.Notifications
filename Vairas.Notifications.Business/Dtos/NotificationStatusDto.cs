namespace Vairas.Notifications.Business.Dtos;

/// <summary>
/// The delivery state of a notification. It is saved as JSON with the operation receipt and returned again when the
/// command is repeated, so the names and the order of the properties must not change.
/// </summary>
public sealed record NotificationStatusDto(Guid NotificationId, NotificationStatus Status, long Revision);
