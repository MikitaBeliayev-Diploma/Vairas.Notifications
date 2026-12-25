namespace Vairas.Notifications.Domain.Constants;

/// <summary>
/// The reasons of the expected errors. A message is shown to the client as the title of the problem, so it must be
/// safe to show and must not name internal details.
/// </summary>
public static class ErrorMessages
{
    public const string AccessDenied = "Access denied.";
    public const string ActiveTemplateExists =
        "The school already has an active template of this type for this audience.";
    public const string AppLinkNotValid = "The link to the application is not a valid HTTPS address.";
    public const string AttemptAlreadyResolved = "The outcome of the delivery attempt is already recorded.";
    public const string AttemptNumberNotValid = "The number of the delivery attempt is not valid.";
    public const string AuthenticationRequired = "Authentication required.";
    public const string AuthorityExpired = "The check of the school authority took too long. Repeat the request.";
    public const string BrokerEnvelopeNotValid = "The broker message has no valid event headers.";
    public const string BusinessRuleRejected = "The command violates a business rule.";
    public const string CancellationTooLate = "Only a pending notification can be cancelled.";
    public const string ContentTooLong = "The text of the notification is too long.";
    public const string DeliveryTransitionNotValid = "The current state of the delivery does not allow this outcome.";
    public const string DependencyUnavailable = "A required dependency is unavailable.";
    public const string EmailContentNotValid = "The subject or an address of the message is not valid.";
    public const string EventAssessmentStatusNotValid = "The message names an unknown status of the assessment result.";
    public const string EventBindingMismatch = "The message names another school or source than its envelope.";
    public const string EventEnvelopeNotValid = "The envelope of the message is not valid.";
    public const string EventFieldDuplicated = "The message contains a field twice.";
    public const string EventFieldNotValid = "A required field of the message is missing or not valid.";
    public const string EventFieldUnexpected = "The message contains a field the service does not know.";
    public const string EventIdReused = "The event ID was already used for a different message.";
    public const string EventIntervalNotValid = "The message names a time interval that ends before it starts.";
    public const string EventLessonKindNotValid = "The message names an unknown kind of lesson.";
    public const string EventNotValid = "The message is not a supported event.";
    public const string EventNumberNotValid = "A number in the message is missing or not positive.";
    public const string EventProducerNotValid = "The message comes from an unknown producer.";
    public const string EventRosterNotValid = "Only a theory lesson has a list of participants.";
    public const string EventSchoolNotValid = "The message names no valid school.";
    public const string EventTimeNotValid = "A time in the message is missing or not in UTC.";
    public const string EvidenceExpired = "The check of the source and its recipients took too long.";
    public const string GmailAuthorizationRequired = "The mail provider is not authorized.";
    public const string GmailDisabled = "The mail provider is switched off.";
    public const string IdempotencyKeyReused = "The idempotency key was already used for a different request.";
    public const string InvalidIdentity = "A valid user token with a session is required.";
    public const string NotDispatchable = "The notification is not due for delivery.";
    public const string NotFound = "Resource not found or not visible.";
    public const string PlaceholderMissing = "A value of a placeholder is missing.";
    public const string PlaceholderUnknown =
        "The template contains a placeholder this type of notification does not support.";
    public const string PlaceholderValueNotValid = "A value of a placeholder contains control characters.";
    public const string ReconciliationRequired = "An unknown delivery needs a definite answer of the provider.";
    public const string RequestNotValid = "The request is not valid.";
    public const string ResourceConflict = "The request conflicts with the current state of the resource.";
    public const string RevisionConflict = "The resource has changed since it was read.";
    public const string SchoolInactive = "The school is not active.";
    public const string SessionInvalid = "The session is not active.";
    public const string SourceBehindEvent = "The source service has not yet applied the change the message reports.";
    public const string SourceContextNotValid = "The notification names an unknown source service.";
    public const string TemplateArchived = "The template is archived.";
    public const string TemplateCatalogueLimit = "The school has more templates than the service can list.";
    public const string TemplateNotValid = "The subject or the body of the template is not valid.";
    public const string TimeNotValid = "The change is dated earlier than the previous change of the resource.";
    public const string UserInactive = "The user is not active.";
    public const string WorkloadTokenUnavailable = "The service could not obtain its own access token.";
}
