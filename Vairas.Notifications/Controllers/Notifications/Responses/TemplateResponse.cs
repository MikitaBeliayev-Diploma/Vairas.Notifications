namespace Vairas.Notifications.Controllers.Notifications.Responses;

/// <summary>School-owned template and its current revision.</summary>
public sealed record TemplateResponse(
    Guid TemplateId,
    NotificationType Type,
    string SubjectTemplate,
    string BodyTemplate,
    TemplateStatus Status,
    long Revision,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string Audience = TemplateAudiences.All
);
