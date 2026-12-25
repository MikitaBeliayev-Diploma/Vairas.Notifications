using Vairas.Notifications.Domain;

namespace Vairas.Notifications.Business;

/// <summary>Create an active school template. Channel belongs to a prepared notification.</summary>
/// <param name="Audience">All (default), Student or Teacher: who receives this wording.</param>
public sealed record CreateTemplateRequest(
    NotificationType Type,
    string SubjectTemplate,
    string BodyTemplate,
    string? Audience = null
);
