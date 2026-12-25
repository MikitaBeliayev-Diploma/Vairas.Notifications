using Vairas.Notifications.Domain;

namespace Vairas.Notifications.Business;

/// <param name="TeacherUserIds">Those of <paramref name="UserIds"/> who receive the notification as the instructor.</param>
public sealed record RecipientScope(
    Guid SchoolId,
    string SchoolName,
    long SchoolRevision,
    Guid[] UserIds,
    DateTimeOffset ValidUntil,
    Guid[]? TeacherUserIds = null
);
