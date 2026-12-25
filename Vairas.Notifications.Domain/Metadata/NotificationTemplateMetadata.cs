namespace Vairas.Notifications.Domain.Metadata;

public static class NotificationTemplateMetadata
{
    public const string TableName = "notification_template";
    public const string TypeColumn = "notification_type";
    public const int SubjectMaxLength = 500;
    public const int BodyMaxLength = 20000;
}
