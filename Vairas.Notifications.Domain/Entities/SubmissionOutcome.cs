namespace Vairas.Notifications.Domain.Entities;

/// <summary>What the mail provider said about one submission.</summary>
public enum SubmissionOutcome
{
    Accepted,
    RetryableRejection,
    PermanentRejection,
    Unknown,
}
