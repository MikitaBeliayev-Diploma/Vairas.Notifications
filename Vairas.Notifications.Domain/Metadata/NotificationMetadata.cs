namespace Vairas.Notifications.Domain.Metadata;

public static class NotificationMetadata
{
    public const string TableName = "notification";
    public const string TypeColumn = "notification_type";

    /// <summary>The only channel the service delivers through.</summary>
    public const string EmailChannel = "Email";

    /// <summary>The correlation ID of the rows written before the column existed.</summary>
    public const string LegacyCorrelationId = "legacy";
    public const int DestinationAddressMaxLength = 254;
    public const int ContactRevisionMaxLength = 100;
    public const int CorrelationIdMaxLength = 128;
}
