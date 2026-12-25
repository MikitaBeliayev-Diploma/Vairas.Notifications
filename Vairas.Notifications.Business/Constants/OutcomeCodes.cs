namespace Vairas.Notifications.Business.Constants;

/// <summary>
/// How a command or a message ended. The codes are stored in the operation receipts and in the inbox, so a value
/// must never change.
/// </summary>
public static class OutcomeCodes
{
    /// <summary>The command was applied.</summary>
    public const string Ok = "OK";

    /// <summary>The message was applied and notifications were prepared.</summary>
    public const string Prepared = "PREPARED";

    /// <summary>The message was applied; it only made earlier notifications obsolete.</summary>
    public const string Invalidated = "INVALIDATED";

    /// <summary>The message was ignored: its source is gone or has already moved on.</summary>
    public const string StaleOrRemovedSource = "STALE_OR_REMOVED_SOURCE";
}
