namespace Vairas.Notifications.Workers;

/// <summary>The trace source and the counters of the workers.</summary>
public static class NotificationTelemetry
{
    public const string Name = TelemetryConstants.ServiceName;

    public static readonly ActivitySource Activity = new(Name);
    public static readonly Meter Meter = new(Name);
    public static readonly Counter<long> Processed = Meter.CreateCounter<long>(TelemetryConstants.ProcessedCounter);
    public static readonly Counter<long> Errors = Meter.CreateCounter<long>(TelemetryConstants.ErrorsCounter);
    public static readonly Counter<long> Events = Meter.CreateCounter<long>(TelemetryConstants.EventsCounter);
    public static readonly Counter<long> DeadLetters = Meter.CreateCounter<long>(TelemetryConstants.DeadLettersCounter);
    public static readonly Counter<long> Deferrals = Meter.CreateCounter<long>(TelemetryConstants.DeferralsCounter);
}
