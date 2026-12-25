namespace Vairas.Notifications.Business.Models;

/// <summary>A notification the delivery worker has to look at.</summary>
public sealed record WorkItem(Guid SchoolId, Guid NotificationId);
