namespace Vairas.Notifications.Domain;

public sealed record NotificationTemplate(
    Guid SchoolId,
    Guid TemplateId,
    NotificationType Type,
    string SubjectTemplate,
    string BodyTemplate,
    TemplateStatus Status,
    long Revision,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string Audience = "All"
)
{
    /// <summary>Who a text is for: every recipient, or only learners or only instructors.</summary>
    public static readonly string[] Audiences = ["All", "Student", "Teacher"];

    /// <summary>The text for one recipient: the one written for that audience, otherwise the one for everybody.</summary>
    public static NotificationTemplate? For(
        IEnumerable<NotificationTemplate> templates,
        NotificationType type,
        bool teacher
    )
    {
        var active = templates.Where(x => x.Status == TemplateStatus.Active && x.Type == type).ToArray();
        return active.SingleOrDefault(x => x.Audience == (teacher ? "Teacher" : "Student"))
            ?? active.SingleOrDefault(x => x.Audience == "All");
    }

    public static NotificationTemplate Create(
        Guid school,
        Guid id,
        NotificationType type,
        string subject,
        string body,
        DateTimeOffset now,
        string audience = "All"
    )
    {
        if (school == Guid.Empty || id == Guid.Empty || !Enum.IsDefined(type) || !Audiences.Contains(audience))
        {
            throw new NotificationRuleException("VALIDATION_FAILED");
        }

        NotificationRenderer.Validate(type, subject, body);
        return new(school, id, type, subject, body, TemplateStatus.Active, 1, now, now, audience);
    }

    public NotificationTemplate Update(string subject, string body, long expectedRevision, DateTimeOffset now)
    {
        RequireEditable(expectedRevision, now);
        NotificationRenderer.Validate(Type, subject, body);
        return this with { SubjectTemplate = subject, BodyTemplate = body, Revision = Revision + 1, UpdatedAt = now };
    }

    public NotificationTemplate Archive(long expectedRevision, DateTimeOffset now)
    {
        RequireEditable(expectedRevision, now);
        return this with { Status = TemplateStatus.Archived, Revision = Revision + 1, UpdatedAt = now };
    }

    private void RequireEditable(long expected, DateTimeOffset now)
    {
        if (expected <= 0 || expected != Revision)
        {
            throw new NotificationRuleException("REVISION_CONFLICT");
        }

        if (Status != TemplateStatus.Active)
        {
            throw new NotificationRuleException("TEMPLATE_ARCHIVED");
        }

        if (now < UpdatedAt)
        {
            throw new NotificationRuleException("INVALID_TIME");
        }
    }
}
