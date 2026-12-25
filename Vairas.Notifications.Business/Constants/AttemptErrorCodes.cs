namespace Vairas.Notifications.Business.Constants;

/// <summary>
/// Why a delivery attempt did not end in acceptance. The codes are stored with the attempt, so a value must never
/// change.
/// </summary>
public static class AttemptErrorCodes
{
    public const string AdmissionExpiredBeforeSubmit = "ADMISSION_EXPIRED_BEFORE_SUBMIT";
    public const string SubmissionDeadlineUnknown = "SUBMISSION_DEADLINE_UNKNOWN";
    public const string WorkerInterrupted = "WORKER_INTERRUPTED";

    public const string GmailAcknowledgementLost = "GMAIL_ACKNOWLEDGEMENT_LOST";
    public const string GmailNotSubmitted = "GMAIL_NOT_SUBMITTED";
    public const string GmailOutcomeUnknown = "GMAIL_OUTCOME_UNKNOWN";
    public const string GmailProfileUnavailable = "GMAIL_PROFILE_UNAVAILABLE";
    public const string GmailReconciliationInconclusive = "GMAIL_RECONCILIATION_INCONCLUSIVE";
    public const string GmailReconciliationUnavailable = "GMAIL_RECONCILIATION_UNAVAILABLE";
    public const string GmailRejected = "GMAIL_REJECTED";
    public const string GmailResponseIncomplete = "GMAIL_RESPONSE_INCOMPLETE";
    public const string GmailSenderMismatch = "GMAIL_SENDER_MISMATCH";
    public const string InvalidEmailContent = "INVALID_EMAIL_CONTENT";
}
