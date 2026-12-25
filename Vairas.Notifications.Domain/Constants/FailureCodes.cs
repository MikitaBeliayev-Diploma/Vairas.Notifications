namespace Vairas.Notifications.Domain.Constants;

/// <summary>
/// Why a notification is not delivered. The codes are stored with the notification and shown to administrators, so a
/// value must never change.
/// </summary>
public static class FailureCodes
{
    public const string ProviderOutcomeUnknown = "PROVIDER_OUTCOME_UNKNOWN";
    public const string ProviderRejected = "PROVIDER_REJECTED";
}
