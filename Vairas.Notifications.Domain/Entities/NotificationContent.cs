namespace Vairas.Notifications.Domain.Entities;

/// <summary>The rendered subject and body of one notification.</summary>
public sealed record NotificationContent(string Subject, string Body);
