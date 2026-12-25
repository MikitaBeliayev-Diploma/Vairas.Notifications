namespace Vairas.Notifications.Business.Models;

/// <summary>The current state of a lesson or an assessment, as its owning service reports it.</summary>
public sealed record SourceFact(
    Guid SchoolId,
    Guid SourceId,
    long Revision,
    string Kind,
    string Status,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    Guid[] EnrollmentIds,
    Guid? TeacherId,
    DateTimeOffset? AssessedAt,
    string? Outcome
);
