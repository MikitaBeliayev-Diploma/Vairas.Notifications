namespace Vairas.Notifications.Business.Models;

/// <summary>How much delivery work waits, across all schools.</summary>
public sealed record DeliveryStats(long Pending, long Unknown, double OldestAgeSeconds);
