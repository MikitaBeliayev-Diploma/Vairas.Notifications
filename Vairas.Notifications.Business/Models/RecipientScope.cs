namespace Vairas.Notifications.Business.Models;

/// <summary>
/// The users School Management names as the recipients of a source, and how long the answer holds. The teachers are
/// those of the users who receive the notification as the instructor.
/// </summary>
public sealed record RecipientScope(
    Guid SchoolId,
    string SchoolName,
    long SchoolRevision,
    Guid[] UserIds,
    DateTimeOffset ValidUntil,
    Guid[]? TeacherUserIds = null
);
