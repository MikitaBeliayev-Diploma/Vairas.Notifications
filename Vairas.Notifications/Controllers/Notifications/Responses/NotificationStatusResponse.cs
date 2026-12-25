namespace Vairas.Notifications.Controllers.Notifications.Responses;

/// <summary>Delivery state. Sent means provider acceptance. No recipient address or body is returned.</summary>
public sealed record NotificationStatusResponse(Guid NotificationId, NotificationStatus Status, long Revision);
