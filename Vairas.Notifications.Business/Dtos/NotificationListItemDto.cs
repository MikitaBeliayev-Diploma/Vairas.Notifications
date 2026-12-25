namespace Vairas.Notifications.Business.Dtos;

/// <summary>
/// One prepared notification as a school administrator sees it (AC-027): what kind, for whom, and how its delivery
/// went. Neither the text nor the address is included.
/// </summary>
public sealed record NotificationListItemDto(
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
