namespace Vairas.Notifications.Domain.Entities;

/// <summary>
/// The wording a school chose for one type of notification and one audience. A school has at most one active
/// template of a type for an audience; an archived template is never changed again.
/// </summary>
public sealed class NotificationTemplate
{
    public required Guid SchoolId { get; init; }
    public required Guid TemplateId { get; init; }
    public NotificationType Type { get; init; }
    public string SubjectTemplate { get; set; } = "";
    public string BodyTemplate { get; set; } = "";
    public TemplateStatus Status { get; set; } = TemplateStatus.Active;
    public long Revision { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string Audience { get; init; } = TemplateAudiences.All;

    /// <summary>The text for one recipient: the one written for that audience, otherwise the one for everybody.</summary>
    public static NotificationTemplate? For(
        IEnumerable<NotificationTemplate> templates,
        NotificationType type,
        bool teacher
    )
    {
        var audience = teacher ? TemplateAudiences.Teacher : TemplateAudiences.Student;
        var active = templates.Where(x => x.Status == TemplateStatus.Active && x.Type == type).ToArray();
        return active.SingleOrDefault(x => x.Audience == audience)
            ?? active.SingleOrDefault(x => x.Audience == TemplateAudiences.All);
    }

    public static NotificationTemplate Create(
        Guid schoolId,
        Guid templateId,
        NotificationType type,
        string subject,
        string body,
        DateTimeOffset now,
        string audience = TemplateAudiences.All
    )
    {
        if (
            schoolId == Guid.Empty
            || templateId == Guid.Empty
            || !Enum.IsDefined(type)
            || !TemplateAudiences.Values.Contains(audience)
        )
        {
            throw new BadRequestException();
        }

        NotificationRenderer.Validate(type, subject, body);
        return new()
        {
            SchoolId = schoolId,
            TemplateId = templateId,
            Type = type,
            SubjectTemplate = subject,
            BodyTemplate = body,
            CreatedAt = now,
            UpdatedAt = now,
            Audience = audience,
        };
    }

    /// <summary>Replaces the wording and moves the template to its next revision.</summary>
    public void Update(string subject, string body, long expectedRevision, DateTimeOffset now)
    {
        RequireEditable(expectedRevision, now);
        NotificationRenderer.Validate(Type, subject, body);
        SubjectTemplate = subject;
        BodyTemplate = body;
        MarkChanged(now);
    }

    /// <summary>Takes the template out of use. Notifications prepared from it keep their text.</summary>
    public void Archive(long expectedRevision, DateTimeOffset now)
    {
        RequireEditable(expectedRevision, now);
        Status = TemplateStatus.Archived;
        MarkChanged(now);
    }

    private void RequireEditable(long expectedRevision, DateTimeOffset now)
    {
        if (expectedRevision <= 0 || expectedRevision != Revision)
        {
            throw new ConflictException(ErrorMessages.RevisionConflict);
        }

        if (Status != TemplateStatus.Active)
        {
            throw new ConflictException(ErrorMessages.TemplateArchived);
        }

        if (now < UpdatedAt)
        {
            throw new BadRequestException(ErrorMessages.TimeNotValid);
        }
    }

    private void MarkChanged(DateTimeOffset now)
    {
        Revision++;
        UpdatedAt = now;
    }
}
