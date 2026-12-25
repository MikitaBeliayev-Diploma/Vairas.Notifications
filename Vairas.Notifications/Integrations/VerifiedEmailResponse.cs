namespace Vairas.Notifications.Integrations;

/// <summary>The confirmed address of an identity, as Authentication knows it.</summary>
internal sealed record VerifiedEmailResponse(
    Guid IdentityId,
    bool Eligible,
    string? Email,
    string Revision,
    DateTimeOffset ValidUntil
);
