namespace Vairas.Notifications.Business.Services;

public sealed class NotificationComposer(DeliveryOptions options) : INotificationComposer
{
    private const string DefaultBody = "{{schoolName}}: open the Vairas application for details: {{appLink}}";
    private const string LessonsPath = "lessons";
    private const string AssessmentsPath = "assessments";
    private const string RoundTripTimeFormat = "O";
    private const string NotRenderable = "The notification could not be rendered.";

    public Notification? Compose(
        SourceMessage message,
        SourceFact source,
        RecipientScope scope,
        ContactEvidence contact,
        NotificationType type,
        IReadOnlyList<NotificationTemplate> templates,
        DateTimeOffset now,
        bool reminder
    )
    {
        var isLesson = source.Kind == SourceKinds.Lesson;
        if (isLesson && source.EndsAt <= now)
        {
            return null;
        }

        var scheduledAt = reminder ? source.StartsAt!.Value.AddMinutes(-options.ReminderMinutes) : now;
        if (reminder && scheduledAt <= now)
        {
            return null;
        }

        var isTeacher = scope.TeacherUserIds?.Contains(contact.UserId) ?? false;
        var template = NotificationTemplate.For(templates, type, isTeacher);
        var content = Render(
            type,
            template?.SubjectTemplate ?? DefaultSubject(type),
            template?.BodyTemplate ?? DefaultBody,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [Placeholders.SchoolName] = scope.SchoolName,
                [Placeholders.AppLink] = AppLink(source, isLesson),
                [Placeholders.StartsAt] = FormatTime(source.StartsAt),
                [Placeholders.EndsAt] = FormatTime(source.EndsAt),
            }
        );
        var context = isLesson ? SourceContexts.Scheduling : SourceContexts.LearningTracking;
        return new()
        {
            SchoolId = source.SchoolId,
            NotificationId = Guid.NewGuid(),
            RecipientUserId = contact.UserId,
            TemplateId = template?.TemplateId,
            TemplateRevision = template?.Revision,
            Type = type,
            Subject = content.Subject,
            Body = content.Body,
            DestinationAddress = contact.Address!,
            ContactRevision = contact.Revision,
            SourceContext = context,
            SourceId = source.SourceId,
            SourceRevision = source.Revision,
            SourceEventId = message.EventId,
            DispatchKey = Notification.ComputeDispatchKey(
                context,
                source.SourceId,
                source.Revision,
                type,
                contact.Revision
            ),
            ScheduledAt = scheduledAt,
            CreatedAt = now,
            UpdatedAt = now,
            CorrelationId = message.CorrelationId,
        };
    }

    /// <summary>
    /// A text that cannot be rendered is not the fault of the message that asked for it: the school name or the
    /// address of the application may be corrected. So the failure is not reported as a refusal of the message, and
    /// the message is tried again.
    /// </summary>
    private static NotificationContent Render(
        NotificationType type,
        string subject,
        string body,
        Dictionary<string, string> values
    )
    {
        try
        {
            return NotificationRenderer.Render(type, subject, body, values);
        }
        catch (VairasBaseException e)
        {
            throw new InvalidOperationException(NotRenderable, e);
        }
    }

    private string AppLink(SourceFact source, bool isLesson)
    {
        var origin = options.ApplicationOrigin.TrimEnd('/');
        var path = isLesson ? LessonsPath : AssessmentsPath;
        return $"{origin}/schools/{source.SchoolId:D}/{path}/{source.SourceId:D}";
    }

    private static string FormatTime(DateTimeOffset? time)
    {
        return time?.ToString(RoundTripTimeFormat, CultureInfo.InvariantCulture) ?? "";
    }

    private static string DefaultSubject(NotificationType type)
    {
        return type switch
        {
            NotificationType.LessonScheduled => "Your lesson was scheduled",
            NotificationType.LessonRescheduled => "Your lesson time changed",
            NotificationType.LessonCancelled => "Your lesson was cancelled",
            NotificationType.LessonReminder => "Your upcoming lesson",
            _ => "An assessment result is available",
        };
    }
}
