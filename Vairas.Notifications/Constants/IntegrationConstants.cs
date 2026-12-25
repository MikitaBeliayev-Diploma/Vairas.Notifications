namespace Vairas.Notifications.Constants;

/// <summary>
/// Outgoing calls: the HTTP clients, the routes that are called and the fixed values sent or expected in those
/// calls. A route whose name ends with <c>Format</c> has placeholders for identifiers and is filled in with
/// <c>string.Format</c>.
/// </summary>
public static class IntegrationConstants
{
    public const string DependenciesClientName = "dependencies";

    public static readonly TimeSpan DependencyTimeout = TimeSpan.FromSeconds(5);

    /// <summary>For how long, in seconds, a checked session is trusted; never longer than the session itself.</summary>
    public const int ActorTrustSeconds = 30;

    /// <summary>For how long, in seconds, a checked address is used; never longer than its owner allows.</summary>
    public const int ContactTrustSeconds = 30;

    /// <summary>An address that its owner declares valid for longer than this is not believed.</summary>
    public const int LongestContactValiditySeconds = 31;

    // Authentication
    public const string TokenPath = "connect/token";
    public const string SessionValidationPath = "internal/v1/sessions/validate";
    public const string VerifiedEmailPathFormat = "internal/v1/identities/{0:D}/verified-email";

    /// <summary>Authentication names a revision of an address by a SHA-256 hash in hexadecimal.</summary>
    public const int EmailRevisionLength = 64;

    // User Management
    public const string SelfProfilePath = "api/v1/users/me";
    public const string NotificationBindingPathFormat = "internal/v1/users/{0:D}/notification-binding";
    public const string ActiveUserStatus = "Active";

    /// <summary>The contact revision of a user who no longer exists.</summary>
    public const string RemovedContactRevision = "removed";

    /// <summary>The contact revision of a user who is not active.</summary>
    public const string InactiveContactRevision = "inactive";

    // School Management
    public const string SchoolPathFormat = "api/v1/schools/{0:D}";
    public const string MembershipsPathFormat = "api/v1/schools/{0:D}/memberships";
    public const string RecipientsPath = "internal/v1/notifications/recipients";
    public const string ActiveSchoolStatus = "Active";
    public const string AdministratorRole = "Administrator";

    // Scheduling and Learning Tracking
    public const string LessonFactPathFormat = "internal/v1/notifications/lessons/{0:D}?schoolId={1:D}";
    public const string AssessmentFactPathFormat = "internal/v1/notifications/assessments/{0:D}?schoolId={1:D}";

    /// <summary>The code with which an owner says that a resource does not exist, as opposed to a route that does not.</summary>
    public const string MissingResourceCode = "NOT_FOUND";

    // Gmail
    public const string GmailClientName = "gmail";

    public static readonly TimeSpan GmailTimeout = TimeSpan.FromSeconds(10);

    public const string GmailProfilePath = "profile";
    public const string GmailSendPath = "messages/send";
    public const string GmailSearchPathFormat = "messages?maxResults=10&q={0}";
    public const string GmailSentMessageQueryFormat = "in:sent rfc822msgid:{0}";
    public const string GmailMetadataPathFormat =
        "messages/{0}?format=metadata&metadataHeaders=Message-ID&metadataHeaders=To&metadataHeaders=From&metadataHeaders=X-Vairas-Content-Hash";
    public const string GmailSentLabel = "SENT";
    public const string MessageIdHeader = "Message-ID";
    public const string FromHeader = "From";
    public const string ToHeader = "To";

    /// <summary>The header by which a message found in the mailbox is recognised as the one that was submitted.</summary>
    public const string ContentHashHeader = "X-Vairas-Content-Hash";

    /// <summary>The domain of the message IDs the service gives to its messages; it resolves nowhere.</summary>
    public const string MessageIdDomain = "@notifications.vairas.invalid";

    /// <summary>The longest ID of a submitted message that is believed to come from the provider.</summary>
    public const int ProviderMessageIdMaxLength = 200;

    // Service Bus
    public const string EventRejectedReason = "NotificationsProcessingFailed";
    public const string EventRejectedDescription =
        "Inspect event identifiers and restore authoritative dependencies before redrive.";
    public const string EventIdProperty = "eventId";
    public const string ProducerProperty = "producer";
    public const string EventTypeProperty = "eventType";
    public const string EventVersionProperty = "eventVersion";
    public const string AggregateIdProperty = "aggregateId";
    public const string AggregateVersionProperty = "aggregateVersion";
    public const string OccurredAtProperty = "occurredAt";
    public const string CorrelationIdProperty = "correlationId";
    public const string SchoolIdField = "schoolId";

    /// <summary>The largest body of a broker message the service reads.</summary>
    public const int EventBodyMaxBytes = 65536;
}
