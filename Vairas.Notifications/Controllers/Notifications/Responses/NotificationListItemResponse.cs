namespace Vairas.Notifications.Controllers.Notifications.Responses;

/// <summary>A prepared notification as a school administrator sees it (AC-027), without its text and address.</summary>
public sealed record NotificationListItemResponse(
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
