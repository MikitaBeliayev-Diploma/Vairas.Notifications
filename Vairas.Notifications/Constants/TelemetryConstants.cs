namespace Vairas.Notifications.Constants;

/// <summary>Names under which the host reports traces, metrics and log scopes.</summary>
public static class TelemetryConstants
{
    public const string ServiceName = "Vairas.Notifications";
    public const string ServiceBusSource = "Azure.Messaging.ServiceBus.*";

    /// <summary>Makes the Service Bus client report its spans, so that they join the trace of the operation.</summary>
    public const string ServiceBusActivitySwitch = "Azure.Experimental.EnableActivitySource";

    public const string ProcessActivity = "notification.process";
    public const string ConsumeActivity = "notification.consume";
    public const string NotificationIdTag = "notification.id";

    public const string PendingGauge = "notifications.pending";
    public const string DeliveryUnknownGauge = "notifications.delivery_unknown";
    public const string OldestAgeGauge = "notifications.oldest_age_seconds";
    public const string ProcessedCounter = "notifications.work.processed";
    public const string ErrorsCounter = "notifications.work.errors";
    public const string EventsCounter = "notifications.events.applied";
    public const string DeadLettersCounter = "notifications.events.dead_lettered";
    public const string DeferralsCounter = "notifications.events.deferred";

    public const string EventIdScope = "EventId";
}
