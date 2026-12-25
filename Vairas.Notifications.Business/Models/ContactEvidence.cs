namespace Vairas.Notifications.Business.Models;

/// <summary>Whether a user may be written to, at which verified address, and how long the answer holds.</summary>
public sealed record ContactEvidence(
    Guid UserId,
    bool Eligible,
    string? Address,
    string Revision,
    DateTimeOffset ValidUntil
);
