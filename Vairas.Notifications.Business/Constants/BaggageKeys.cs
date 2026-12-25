namespace Vairas.Notifications.Business.Constants;

/// <summary>Names of the values a worker carries along with the current activity.</summary>
public static class BaggageKeys
{
    /// <summary>The correlation ID of the message a notification came from; requests to other services repeat it.</summary>
    public const string CorrelationId = "correlationId";
}
