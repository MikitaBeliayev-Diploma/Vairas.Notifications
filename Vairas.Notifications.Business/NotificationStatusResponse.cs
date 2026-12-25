using Vairas.Notifications.Domain;

namespace Vairas.Notifications.Business;

/// <summary>Delivery state. Sent means provider acceptance. No recipient address or body is returned.</summary>
public sealed record NotificationStatusResponse(Guid NotificationId, NotificationStatus Status, long Revision);

/// <summary>
/// One prepared notification as a school administrator sees it (AC-027): what kind, for whom, and how its delivery went.
/// Neither the text nor the address is included.
/// </summary>
public sealed record NotificationListItem(
    Guid NotificationId,
    NotificationType Type,
    Guid RecipientUserId,
    NotificationStatus Status,
    int AttemptCount,
    DateTimeOffset ScheduledAt,
    DateTimeOffset? SentAt,
    string? FailureCode,
    DateTimeOffset UpdatedAt
);
