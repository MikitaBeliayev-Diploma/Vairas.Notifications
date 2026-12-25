namespace Vairas.Notifications.Controllers.Notifications.Requests;

/// <summary>Create an active school template. Channel belongs to a prepared notification.</summary>
/// <param name="Type">The kind of notification this template words.</param>
/// <param name="SubjectTemplate">The subject line, with placeholders.</param>
/// <param name="BodyTemplate">The text of the message, with placeholders.</param>
/// <param name="Audience">All (default), Student or Teacher: who receives this wording.</param>
public sealed record CreateTemplateRequest(
    NotificationType Type,
    string SubjectTemplate,
    string BodyTemplate,
    string? Audience = null
);
