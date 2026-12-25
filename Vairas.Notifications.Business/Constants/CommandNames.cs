namespace Vairas.Notifications.Business.Constants;

/// <summary>
/// Names of the commands. They are stored in the operation receipts and are part of the command fingerprint, so a
/// value must never change.
/// </summary>
public static class CommandNames
{
    public const string CreateTemplate = "CreateTemplate";
    public const string UpdateTemplate = "UpdateTemplate";
    public const string ArchiveTemplate = "ArchiveTemplate";
    public const string CancelPendingNotification = "CancelPendingNotification";
}
