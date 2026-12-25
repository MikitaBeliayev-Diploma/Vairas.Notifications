namespace Vairas.Notifications.Business.Models;

/// <summary>
/// What identifies one command of one actor. It is used to find a repetition of the command and to write its
/// receipt.
/// </summary>
public sealed record NotificationCommandContext(
    Guid SchoolId,
    Guid OperationId,
    Guid TargetId,
    NotificationActor Actor,
    string CommandName,
    string Fingerprint
);
