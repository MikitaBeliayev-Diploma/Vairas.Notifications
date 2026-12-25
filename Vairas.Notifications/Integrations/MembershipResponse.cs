namespace Vairas.Notifications.Integrations;

internal sealed record MembershipResponse(Guid UserId, string Role, DateTimeOffset StartedAt, DateTimeOffset? EndedAt);
