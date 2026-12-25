namespace Vairas.Notifications.Business.Services;

/// <summary>
/// What a message of Scheduling or Learning Tracking must look like, and the hash that tells a repeated message from
/// another message with the same ID.
/// </summary>
public static class SourceMessagePolicy
{
    private const int SupportedVersion = 1;
    private const int MaxPayloadLength = 65536;
    private const int MaxPayloadDepth = 16;

    private const string SchoolId = "schoolId";
    private const string LessonId = "lessonId";
    private const string AssessmentId = "assessmentId";
    private const string LessonKind = "lessonKind";
    private const string TeacherId = "teacherId";
    private const string EnrollmentId = "enrollmentId";
    private const string GroupId = "groupId";
    private const string VehicleId = "vehicleId";
    private const string StartsAt = "startsAt";
    private const string EndsAt = "endsAt";
    private const string PreviousStartsAt = "previousStartsAt";
    private const string PreviousEndsAt = "previousEndsAt";
    private const string CancelledAt = "cancelledAt";
    private const string GroupMembershipRevision = "groupMembershipRevision";
    private const string ScheduledDurationMinutes = "scheduledDurationMinutes";
    private const string AssessedAt = "assessedAt";
    private const string Version = "version";
    private const string Status = "status";

    private static readonly string[] LessonFields =
    [
        SchoolId,
        LessonId,
        LessonKind,
        TeacherId,
        EnrollmentId,
        GroupId,
        VehicleId,
        StartsAt,
        EndsAt,
        PreviousStartsAt,
        PreviousEndsAt,
        CancelledAt,
        GroupMembershipRevision,
        ScheduledDurationMinutes,
    ];

    private static readonly string[] AssessmentFields =
    [
        SchoolId,
        AssessmentId,
        EnrollmentId,
        AssessedAt,
        Version,
        Status,
    ];

    /// <summary>
    /// Refuses a message with a broken envelope, an unknown type, an unknown or missing field, or a payload about
    /// another school or source than the envelope names. Returns the hash of the message; two messages with the same
    /// fields have the same hash, whatever the order of the fields.
    /// </summary>
    public static string ValidateAndHash(SourceMessage message)
    {
        RequireValidEnvelope(message);
        var isLesson = message.Producer == SourceProducers.Scheduling;
        using var document = JsonDocument.Parse(
            message.Payload,
            new JsonDocumentOptions { MaxDepth = MaxPayloadDepth }
        );
        var payload = document.RootElement;
        RequireBoundPayload(message, payload, isLesson);
        var allowedFields = isLesson ? LessonFields : AssessmentFields;
        foreach (var property in payload.EnumerateObject())
        {
            if (!allowedFields.Contains(property.Name, StringComparer.Ordinal))
            {
                throw new BadRequestException(ErrorMessages.EventFieldUnexpected);
            }
        }

        if (isLesson)
        {
            RequireLessonFields(message.EventType, payload);
        }
        else
        {
            RequireAssessmentFields(message.EventType, payload);
        }

        return Hash(message, payload);
    }

    /// <summary>The stored name of the service that sent a message.</summary>
    public static string ContextOf(string producer)
    {
        return producer switch
        {
            SourceProducers.Scheduling => SourceContexts.Scheduling,
            SourceProducers.Learning => SourceContexts.LearningTracking,
            _ => throw new BadRequestException(ErrorMessages.EventProducerNotValid),
        };
    }

    /// <summary>The name the service a notification is about gives itself in its messages.</summary>
    public static string ProducerOf(string context)
    {
        return context switch
        {
            SourceContexts.Scheduling => SourceProducers.Scheduling,
            SourceContexts.LearningTracking => SourceProducers.Learning,
            _ => throw new BadRequestException(ErrorMessages.SourceContextNotValid),
        };
    }

    private static void RequireValidEnvelope(SourceMessage message)
    {
        if (
            message.EventId == Guid.Empty
            || message.SchoolId == Guid.Empty
            || message.SourceId == Guid.Empty
            || message.SourceRevision < 1
            || message.EventVersion != SupportedVersion
            || message.OccurredAt == default
            || message.OccurredAt.Offset != TimeSpan.Zero
            || message.Payload.Length > MaxPayloadLength
            || message.CorrelationId.Length is < 1 or > NotificationMetadata.CorrelationIdMaxLength
            || message.CorrelationId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.'))
        )
        {
            throw new BadRequestException(ErrorMessages.EventEnvelopeNotValid);
        }

        var allowed = message.Producer switch
        {
            SourceProducers.Scheduling => SourceEvents.OfScheduling,
            SourceProducers.Learning => SourceEvents.OfLearning,
            _ => [],
        };
        if (!allowed.Contains(message.EventType, StringComparer.Ordinal))
        {
            throw new BadRequestException(ErrorMessages.EventNotValid);
        }
    }

    private static void RequireBoundPayload(SourceMessage message, JsonElement payload, bool isLesson)
    {
        if (
            payload.ValueKind != JsonValueKind.Object
            || !payload.TryGetProperty(SchoolId, out var school)
            || school.ValueKind != JsonValueKind.String
            || !school.TryGetGuid(out var schoolId)
            || schoolId != message.SchoolId
            || !payload.TryGetProperty(isLesson ? LessonId : AssessmentId, out var source)
            || source.ValueKind != JsonValueKind.String
            || !source.TryGetGuid(out var sourceId)
            || sourceId != message.SourceId
        )
        {
            throw new BadRequestException(ErrorMessages.EventBindingMismatch);
        }
    }

    private static void RequireLessonFields(string eventType, JsonElement payload)
    {
        var kind = RequireString(payload, LessonKind);
        RequireId(payload, TeacherId);
        switch (kind)
        {
            case LessonKinds.Practical:
                RequireId(payload, EnrollmentId);
                RequireId(payload, VehicleId);
                break;
            case LessonKinds.Theory:
                RequireId(payload, GroupId);
                break;
            default:
                throw new BadRequestException(ErrorMessages.EventLessonKindNotValid);
        }

        if (
            eventType
            is SourceEvents.LessonScheduled
                or SourceEvents.LessonRescheduled
                or SourceEvents.LessonCompleted
                or SourceEvents.LessonNoShow
        )
        {
            RequireInterval(payload, StartsAt, EndsAt);
        }

        switch (eventType)
        {
            case SourceEvents.LessonRescheduled:
                RequireInterval(payload, PreviousStartsAt, PreviousEndsAt);
                break;
            case SourceEvents.LessonCancelled:
                RequireTime(payload, CancelledAt);
                break;
            case SourceEvents.LessonCompleted:
                RequirePositiveNumber(payload, ScheduledDurationMinutes);
                break;
            case SourceEvents.LessonParticipantsChanged:
                if (kind != LessonKinds.Theory)
                {
                    throw new BadRequestException(ErrorMessages.EventRosterNotValid);
                }

                RequirePositiveNumber(payload, GroupMembershipRevision);
                break;
        }
    }

    private static void RequireAssessmentFields(string eventType, JsonElement payload)
    {
        RequireId(payload, EnrollmentId);
        if (eventType != SourceEvents.AssessmentResultRevised)
        {
            RequireTime(payload, AssessedAt);
            return;
        }

        RequirePositiveNumber(payload, Version);
        if (
            RequireString(payload, Status)
            is not (SourceStatuses.Recorded or SourceStatuses.Annulled or SourceStatuses.ReviewRequired)
        )
        {
            throw new BadRequestException(ErrorMessages.EventAssessmentStatusNotValid);
        }
    }

    /// <summary>
    /// The hash covers what the message says, not how it is written: the fields of the payload are sorted by name.
    /// The form is stored in the inbox, so it must never change.
    /// </summary>
    private static string Hash(SourceMessage message, JsonElement payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("producer", message.Producer);
            writer.WriteString("type", message.EventType);
            writer.WriteNumber("version", message.EventVersion);
            writer.WriteNumber("revision", message.SourceRevision);
            writer.WriteString("occurredAt", message.OccurredAt);
            writer.WriteString("correlationId", message.CorrelationId);
            writer.WritePropertyName("payload");
            WriteCanonical(writer, payload);
            writer.WriteEndObject();
        }

        return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()));
    }

    private static string RequireString(JsonElement value, string name)
    {
        return value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()!
            : throw new BadRequestException(ErrorMessages.EventFieldNotValid);
    }

    private static void RequireId(JsonElement value, string name)
    {
        if (
            !value.TryGetProperty(name, out var property)
            || property.ValueKind != JsonValueKind.String
            || !property.TryGetGuid(out var id)
            || id == Guid.Empty
        )
        {
            throw new BadRequestException(ErrorMessages.EventFieldNotValid);
        }
    }

    private static DateTimeOffset RequireTime(JsonElement value, string name)
    {
        if (
            !value.TryGetProperty(name, out var property)
            || property.ValueKind != JsonValueKind.String
            || !property.TryGetDateTimeOffset(out var time)
            || time == default
            || time.Offset != TimeSpan.Zero
        )
        {
            throw new BadRequestException(ErrorMessages.EventTimeNotValid);
        }

        return time;
    }

    private static void RequireInterval(JsonElement value, string start, string end)
    {
        if (RequireTime(value, start) >= RequireTime(value, end))
        {
            throw new BadRequestException(ErrorMessages.EventIntervalNotValid);
        }
    }

    private static void RequirePositiveNumber(JsonElement value, string name)
    {
        if (
            !value.TryGetProperty(name, out var property)
            || property.ValueKind != JsonValueKind.Number
            || !property.TryGetInt64(out var number)
            || number < 1
        )
        {
            throw new BadRequestException(ErrorMessages.EventNumberNotValid);
        }
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in value.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal))
                {
                    if (!names.Add(property.Name))
                    {
                        throw new BadRequestException(ErrorMessages.EventFieldDuplicated);
                    }

                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                {
                    WriteCanonical(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }
}
