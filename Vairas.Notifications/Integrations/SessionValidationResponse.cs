namespace Vairas.Notifications.Integrations;

internal sealed record SessionValidationResponse(
    bool Active,
    Guid IdentityId,
    Guid SessionId,
    DateTimeOffset ValidUntil
);
