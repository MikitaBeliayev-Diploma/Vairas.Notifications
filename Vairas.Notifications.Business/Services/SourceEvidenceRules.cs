namespace Vairas.Notifications.Business.Services;

/// <summary>
/// What the service accepts from the owners of a lesson, an assessment, the recipients and their contacts. An answer
/// that does not fit is treated as an unavailable dependency: the work is tried again, nothing is sent on a guess.
/// </summary>
public static class SourceEvidenceRules
{
    private const int MaxEnrollments = 500;

    /// <summary>
    /// An answer is trusted for 30 seconds. One second of tolerance keeps a small backward step of the clock from
    /// being read as an answer that is valid for too long.
    /// </summary>
    private const int LongestTrustSeconds = 31;

    /// <summary>The answer must be about the asked source and must be complete for its kind.</summary>
    public static void RequireBoundTo(SourceFact source, Guid schoolId, Guid sourceId, string producer)
    {
        var expectedKind = producer == SourceProducers.Scheduling ? SourceKinds.Lesson : SourceKinds.Assessment;
        if (
            source.SchoolId != schoolId
            || source.SourceId != sourceId
            || source.Revision < 1
            || source.Kind != expectedKind
            || source.EnrollmentIds is null
            || source.EnrollmentIds.Length > MaxEnrollments
            || source.EnrollmentIds.Any(x => x == Guid.Empty)
            || !HasKnownStatus(source)
            || source.Kind == SourceKinds.Lesson && !HasLessonDetails(source)
        )
        {
            throw new ServiceUnavailableException();
        }
    }

    public static void RequireValidScope(SourceFact source, RecipientScope scope, int maxRecipients, DateTimeOffset now)
    {
        if (
            scope.SchoolId != source.SchoolId
            || scope.SchoolRevision < 1
            || scope.UserIds is null
            || scope.UserIds.Length > maxRecipients
            || scope.UserIds.Any(x => x == Guid.Empty)
            || scope.UserIds.Distinct().Count() != scope.UserIds.Length
            || string.IsNullOrWhiteSpace(scope.SchoolName)
        )
        {
            throw new ServiceUnavailableException();
        }

        RequireFresh(scope.ValidUntil, now);
    }

    /// <summary>The contact must belong to one of the expected users and name an address that can be stored.</summary>
    public static void RequireValidContact(ContactEvidence contact, Guid[] userIds, DateTimeOffset now)
    {
        if (
            !userIds.Contains(contact.UserId)
            || contact.Revision.Length is < 1 or > NotificationMetadata.ContactRevisionMaxLength
            || string.IsNullOrWhiteSpace(contact.Address)
            || contact.Address.Length > NotificationMetadata.DestinationAddressMaxLength
            || contact.Address.Any(char.IsControl)
        )
        {
            throw new ServiceUnavailableException();
        }

        RequireFresh(contact.ValidUntil, now);
    }

    /// <summary>An answer must still hold and must not reach further into the future than it can.</summary>
    public static void RequireFresh(DateTimeOffset validUntil, DateTimeOffset now)
    {
        if (validUntil <= now || validUntil > now.AddSeconds(LongestTrustSeconds))
        {
            throw new ServiceUnavailableException(ErrorMessages.EvidenceExpired);
        }
    }

    /// <summary>
    /// Whether notifications about earlier revisions of the source only became obsolete, or the source itself no
    /// longer calls for any notification (a completed lesson, an annulled result).
    /// </summary>
    public static bool IsCurrent(SourceFact source)
    {
        return source.Kind == SourceKinds.Lesson
            ? source.Status is SourceStatuses.Scheduled or SourceStatuses.Cancelled
            : source.Status == SourceStatuses.Recorded;
    }

    /// <summary>The notification the current state of the source calls for, or null when it calls for none.</summary>
    public static NotificationType? NotificationTypeFor(SourceFact source, string eventType)
    {
        if (source.Kind == SourceKinds.Assessment)
        {
            if (source.Status != SourceStatuses.Recorded)
            {
                return null;
            }

            return source.Outcome switch
            {
                AssessmentOutcomes.Passed => NotificationType.AssessmentPassed,
                AssessmentOutcomes.Failed => NotificationType.AssessmentFailed,
                _ => throw new ServiceUnavailableException(),
            };
        }

        return source.Status switch
        {
            SourceStatuses.Cancelled => NotificationType.LessonCancelled,
            SourceStatuses.Scheduled when eventType == SourceEvents.LessonScheduled => NotificationType.LessonScheduled,
            SourceStatuses.Scheduled => NotificationType.LessonRescheduled,
            _ => null,
        };
    }

    /// <summary>Whether a prepared notification of this type still tells the truth about the source.</summary>
    public static bool IsAllowedFor(SourceFact source, NotificationType type, DateTimeOffset now)
    {
        if (source.Kind == SourceKinds.Lesson)
        {
            var expectedStatus =
                type == NotificationType.LessonCancelled ? SourceStatuses.Cancelled : SourceStatuses.Scheduled;
            return source.Status == expectedStatus && source.EndsAt > now;
        }

        if (source.Status != SourceStatuses.Recorded)
        {
            return false;
        }

        return source.Outcome == AssessmentOutcomes.Passed
            ? type == NotificationType.AssessmentPassed
            : source.Outcome == AssessmentOutcomes.Failed && type == NotificationType.AssessmentFailed;
    }

    private static bool HasKnownStatus(SourceFact source)
    {
        return source.Kind == SourceKinds.Lesson
            ? source.Status
                is SourceStatuses.Scheduled
                    or SourceStatuses.Cancelled
                    or SourceStatuses.Completed
                    or SourceStatuses.NoShow
            : source.Status is SourceStatuses.Recorded or SourceStatuses.ReviewRequired or SourceStatuses.Annulled;
    }

    private static bool HasLessonDetails(SourceFact source)
    {
        return source.StartsAt is not null
            && source.EndsAt is not null
            && source.EndsAt > source.StartsAt
            && source.TeacherId is not null
            && source.TeacherId != Guid.Empty;
    }
}
