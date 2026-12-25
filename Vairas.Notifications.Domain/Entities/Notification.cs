namespace Vairas.Notifications.Domain.Entities;

/// <summary>
/// One message for one recipient: the text and the address as they were when it was prepared, and the state of its
/// delivery. The text, the address and the source never change. The delivery state does not depend on a provider;
/// only a definite rejection permits another submission.
/// </summary>
public sealed class Notification
{
    /// <summary>After this many submissions the notification is given up.</summary>
    public const int MaxAttempts = 3;

    private const int FirstRetryDelayMinutes = 1;
    private const int LaterRetryDelayMinutes = 5;

    public required Guid SchoolId { get; init; }
    public required Guid NotificationId { get; init; }
    public required Guid RecipientUserId { get; init; }
    public Guid? TemplateId { get; init; }
    public long? TemplateRevision { get; init; }
    public NotificationType Type { get; init; }
    public string Channel { get; init; } = NotificationMetadata.EmailChannel;
    public string Subject { get; init; } = "";
    public string Body { get; init; } = "";
    public string DestinationAddress { get; init; } = "";
    public string ContactRevision { get; init; } = "";
    public string SourceContext { get; init; } = "";
    public required Guid SourceId { get; init; }
    public long SourceRevision { get; init; }
    public required Guid SourceEventId { get; init; }
    public string DispatchKey { get; init; } = "";
    public DateTimeOffset ScheduledAt { get; init; }
    public NotificationStatus Status { get; set; } = NotificationStatus.Pending;
    public long Revision { get; set; } = 1;
    public int AttemptCount { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? FailureCode { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string CorrelationId { get; init; } = NotificationMetadata.LegacyCorrelationId;

    /// <summary>A sent, cancelled or failed notification is never touched again.</summary>
    public bool IsFinished =>
        Status is NotificationStatus.Sent or NotificationStatus.Cancelled or NotificationStatus.Failed;

    /// <summary>Starts a submission: the notification must be pending and due, and attempts must be left.</summary>
    public void Begin(long expectedRevision, DateTimeOffset now)
    {
        RequireRevision(expectedRevision, now);
        if (
            Status != NotificationStatus.Pending
            || now < ScheduledAt
            || NextAttemptAt > now
            || AttemptCount >= MaxAttempts
        )
        {
            throw new UnprocessableEntityException(ErrorMessages.NotDispatchable);
        }

        Status = NotificationStatus.Sending;
        AttemptCount++;
        NextAttemptAt = null;
        FailureCode = null;
        MarkChanged(now);
    }

    /// <summary>
    /// Records what the provider said. An accepted message is sent. An unknown outcome waits for reconciliation and
    /// is never submitted again by itself. A rejection that may pass is tried again later while attempts are left;
    /// any other rejection ends the delivery. A reconciled outcome is the answer to a question about an earlier
    /// unknown submission.
    /// </summary>
    public void Complete(SubmissionOutcome outcome, DateTimeOffset now, bool reconciled = false)
    {
        var answersUnknown = Status == NotificationStatus.DeliveryUnknown && reconciled;
        if (
            !Enum.IsDefined(outcome)
            || AttemptCount is < 1 or > MaxAttempts
            || now < UpdatedAt
            || Status != NotificationStatus.Sending && !answersUnknown
        )
        {
            throw new UnprocessableEntityException(ErrorMessages.DeliveryTransitionNotValid);
        }

        if (Status == NotificationStatus.DeliveryUnknown && outcome == SubmissionOutcome.Unknown)
        {
            throw new UnprocessableEntityException(ErrorMessages.ReconciliationRequired);
        }

        switch (outcome)
        {
            case SubmissionOutcome.Accepted:
                Status = NotificationStatus.Sent;
                SentAt = now;
                FailureCode = null;
                break;
            case SubmissionOutcome.Unknown:
                Status = NotificationStatus.DeliveryUnknown;
                FailureCode = FailureCodes.ProviderOutcomeUnknown;
                break;
            case SubmissionOutcome.RetryableRejection when AttemptCount < MaxAttempts:
                Status = NotificationStatus.Pending;
                NextAttemptAt = now.AddMinutes(AttemptCount == 1 ? FirstRetryDelayMinutes : LaterRetryDelayMinutes);
                FailureCode = FailureCodes.ProviderRejected;
                break;
            default:
                Status = NotificationStatus.Failed;
                FailureCode = FailureCodes.ProviderRejected;
                break;
        }

        MarkChanged(now);
    }

    /// <summary>Cancels a notification that is still waiting; later it is too late.</summary>
    public void Cancel(long expectedRevision, DateTimeOffset now)
    {
        RequireRevision(expectedRevision, now);
        if (Status != NotificationStatus.Pending)
        {
            throw new ConflictException(ErrorMessages.CancellationTooLate);
        }

        Status = NotificationStatus.Cancelled;
        CancelledAt = now;
        NextAttemptAt = null;
        MarkChanged(now);
    }

    /// <summary>
    /// The same message for the new address of the recipient. It starts as a new pending notification and is due
    /// when this one was, but not before now.
    /// </summary>
    public Notification ReplaceForContact(
        Guid notificationId,
        string destinationAddress,
        string contactRevision,
        DateTimeOffset now
    )
    {
        return new()
        {
            SchoolId = SchoolId,
            NotificationId = notificationId,
            RecipientUserId = RecipientUserId,
            TemplateId = TemplateId,
            TemplateRevision = TemplateRevision,
            Type = Type,
            Subject = Subject,
            Body = Body,
            DestinationAddress = destinationAddress,
            ContactRevision = contactRevision,
            SourceContext = SourceContext,
            SourceId = SourceId,
            SourceRevision = SourceRevision,
            SourceEventId = SourceEventId,
            DispatchKey = ComputeDispatchKey(SourceContext, SourceId, SourceRevision, Type, contactRevision),
            ScheduledAt = ScheduledAt > now ? ScheduledAt : now,
            CreatedAt = now,
            UpdatedAt = now,
            CorrelationId = CorrelationId,
        };
    }

    /// <summary>
    /// What makes two prepared messages the same message: the source at one revision, the type and the contact of
    /// the recipient. The key is stored, so its form must never change.
    /// </summary>
    public static string ComputeDispatchKey(
        string sourceContext,
        Guid sourceId,
        long sourceRevision,
        NotificationType type,
        string contactRevision
    )
    {
        var intent = $"{sourceContext}|{sourceId:D}|{sourceRevision}|{type}|{contactRevision}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(intent)));
    }

    /// <summary>
    /// The name of one submission for the provider. It is the same every time the same attempt is repeated, so the
    /// provider can recognize a repetition.
    /// </summary>
    public static string ProviderKey(Guid schoolId, Guid notificationId, int attempt)
    {
        if (schoolId == Guid.Empty || notificationId == Guid.Empty || attempt is < 1 or > MaxAttempts)
        {
            throw new UnprocessableEntityException(ErrorMessages.AttemptNumberNotValid);
        }

        return $"{schoolId:N}/{notificationId:N}/{attempt}";
    }

    private void RequireRevision(long expectedRevision, DateTimeOffset now)
    {
        if (expectedRevision <= 0 || Revision != expectedRevision)
        {
            throw new ConflictException(ErrorMessages.RevisionConflict);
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
