namespace Vairas.Notifications.Domain;

public enum SubmissionOutcome
{
    Accepted,
    RetryableRejection,
    PermanentRejection,
    Unknown,
}
