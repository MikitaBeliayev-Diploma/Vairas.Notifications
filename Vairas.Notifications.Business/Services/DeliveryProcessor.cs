namespace Vairas.Notifications.Business.Services;

/// <summary>
/// Delivers one notification. The provider is never called inside a database transaction: the claim of an attempt is
/// committed first, the answer is written afterwards. A crash in between leaves an attempt without an answer, and
/// such an attempt is treated as unknown, never repeated on a guess.
/// </summary>
public sealed class DeliveryProcessor(
    IUnitOfWork unitOfWork,
    INotificationRepository notifications,
    IWorkQueueRepository workQueue,
    ISourceFactClient sources,
    IRecipientScopeClient recipients,
    IContactEvidenceClient contactEvidence,
    IEmailProvider provider,
    DeliveryOptions options,
    TimeProvider clock
) : IDeliveryProcessor
{
    /// <summary>The answers of the owners are used for this long after the first question.</summary>
    private const int AdmissionSeconds = 30;

    /// <summary>An unknown submission is asked about again after this many seconds.</summary>
    private const int ReconciliationDelaySeconds = 30;
    private const string AttemptMissing = "Unknown delivery has no attempt.";

    public async Task<NotificationStatus?> ProcessAsync(WorkItem work, CancellationToken ct)
    {
        Notification? notification;
        DeliveryAttempt? attempt;
        await using (await unitOfWork.BeginDeliveryTransactionAsync(work.SchoolId, ct))
        {
            notification = await notifications.FindAsync(work.SchoolId, work.NotificationId, ct);
            attempt = await notifications.FindLatestAttemptAsync(work.SchoolId, work.NotificationId, ct);
        }

        if (notification is null || notification.IsFinished)
        {
            return notification?.Status;
        }

        Activity.Current?.AddBaggage(BaggageKeys.CorrelationId, notification.CorrelationId);
        switch (notification.Status)
        {
            case NotificationStatus.Sending:
                await GiveUpInterruptedAsync(work, ct);
                break;
            case NotificationStatus.DeliveryUnknown:
                await ReconcileAsync(work, notification, attempt, ct);
                break;
            default:
                await SubmitAsync(work, notification, ct);
                break;
        }

        return await ReadStatusAsync(work, ct);
    }

    private async Task<NotificationStatus?> ReadStatusAsync(WorkItem work, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginDeliveryTransactionAsync(work.SchoolId, ct);
        var notification = await notifications.FindAsync(work.SchoolId, work.NotificationId, ct);
        return notification?.Status;
    }

    /// <summary>
    /// A submission that has been running for too long was interrupted: its worker is gone and nobody knows whether
    /// the provider got the message. The outcome is recorded as unknown.
    /// </summary>
    private async Task GiveUpInterruptedAsync(WorkItem work, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginDeliveryTransactionAsync(work.SchoolId, ct);
        var notification = await notifications.FindAsync(work.SchoolId, work.NotificationId, ct);
        var attempt = await notifications.FindLatestAttemptAsync(work.SchoolId, work.NotificationId, ct);
        if (
            notification is not { Status: NotificationStatus.Sending }
            || attempt is not { Status: AttemptStatus.Started }
        )
        {
            return;
        }

        var now = await unitOfWork.GetDatabaseTimeAsync(ct);
        if (now < attempt.StartedAt.AddSeconds(options.SendingTimeoutSeconds))
        {
            return;
        }

        notification.Complete(SubmissionOutcome.Unknown, now);
        attempt.Finish(AttemptStatus.Unknown, now, attempt.ProviderMessageId, AttemptErrorCodes.WorkerInterrupted);
        await transaction.CommitAsync(ct);
    }

    /// <summary>Asks the provider what became of the unknown submission; without a definite answer it asks later.</summary>
    private async Task ReconcileAsync(
        WorkItem work,
        Notification notification,
        DeliveryAttempt? attempt,
        CancellationToken ct
    )
    {
        if (attempt is null)
        {
            throw new InvalidOperationException(AttemptMissing);
        }

        var answer = await provider.ReconcileAsync(notification, attempt, ct);
        if (answer.Outcome == SubmissionOutcome.Unknown)
        {
            await workQueue.DeferAsync(work, ReconciliationDelaySeconds, ct);
            return;
        }

        await RecordAnswerAsync(work, attempt.AttemptId, answer, ct);
    }

    /// <summary>
    /// Submits a waiting notification. Before that it asks the owners again: a notification whose source changed or
    /// whose recipient may no longer be written to is cancelled, and one whose recipient has a new address is
    /// replaced by a notification to that address.
    /// </summary>
    private async Task SubmitAsync(WorkItem work, Notification seen, CancellationToken ct)
    {
        var admittedUntil = clock.GetUtcNow().AddSeconds(AdmissionSeconds);
        var producer = SourceMessagePolicy.ProducerOf(seen.SourceContext);
        var source = await sources.FindSourceAsync(producer, work.SchoolId, seen.SourceId, ct);
        if (source is not null)
        {
            SourceEvidenceRules.RequireBoundTo(source, work.SchoolId, seen.SourceId, producer);
        }

        var valid =
            source is not null
            && source.Revision == seen.SourceRevision
            && SourceEvidenceRules.IsAllowedFor(source, seen.Type, clock.GetUtcNow());
        var scope = valid ? await recipients.GetRecipientsAsync(source!, ct) : null;
        if (scope is not null)
        {
            SourceEvidenceRules.RequireValidScope(source!, scope, options.MaxRecipients, clock.GetUtcNow());
        }

        var contact =
            scope?.UserIds.Contains(seen.RecipientUserId) == true
                ? await contactEvidence.GetContactAsync(seen.RecipientUserId, ct)
                : null;
        if (scope is not null)
        {
            RequireFresh(scope.ValidUntil);
        }

        if (contact is not null)
        {
            RequireFresh(contact.ValidUntil);
            if (contact.Eligible)
            {
                SourceEvidenceRules.RequireValidContact(contact, [seen.RecipientUserId], clock.GetUtcNow());
            }
        }

        RequireFresh(admittedUntil);
        DeliveryAttempt attempt;
        await using (var transaction = await unitOfWork.BeginDeliveryTransactionAsync(work.SchoolId, ct))
        {
            var current = await notifications.FindAsync(work.SchoolId, work.NotificationId, ct);
            if (current is not { Status: NotificationStatus.Pending } || current.Revision != seen.Revision)
            {
                return;
            }

            var now = await unitOfWork.GetDatabaseTimeAsync(ct);
            if (
                !valid
                || contact is not { Eligible: true }
                || !SourceEvidenceRules.IsAllowedFor(source!, seen.Type, clock.GetUtcNow())
            )
            {
                current.Cancel(current.Revision, now);
                await transaction.CommitAsync(ct);
                return;
            }

            RequireFresh(scope!.ValidUntil);
            RequireFresh(contact.ValidUntil);
            RequireFresh(admittedUntil);
            if (contact.Revision != seen.ContactRevision || contact.Address != seen.DestinationAddress)
            {
                await ReplaceForContactAsync(current, contact, now, ct);
                await transaction.CommitAsync(ct);
                return;
            }

            if (now < current.ScheduledAt || current.NextAttemptAt > now)
            {
                return;
            }

            current.Begin(current.Revision, now);
            attempt = new()
            {
                SchoolId = work.SchoolId,
                AttemptId = Guid.NewGuid(),
                NotificationId = work.NotificationId,
                Number = current.AttemptCount,
                ProviderKey = Notification.ProviderKey(work.SchoolId, work.NotificationId, current.AttemptCount),
                StartedAt = now,
            };
            notifications.AddAttempt(attempt);
            RequireFresh(contact.ValidUntil);
            RequireFresh(scope.ValidUntil);
            RequireFresh(admittedUntil);
            await transaction.CommitAsync(ct);
        }

        // The submission runs outside any transaction. A crash from here on is recovered as an unknown outcome.
        var submitUntil = new[] { admittedUntil, scope!.ValidUntil, contact!.ValidUntil }.Min();
        var answer = await SubmitWithinAsync(seen, attempt, submitUntil, ct);
        await RecordAnswerAsync(work, attempt.AttemptId, answer, ct);
    }

    /// <summary>Cancels the notification to the old address and prepares the same message for the new one.</summary>
    private async Task ReplaceForContactAsync(
        Notification current,
        ContactEvidence contact,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        current.Cancel(current.Revision, now);
        var replacement = current.ReplaceForContact(Guid.NewGuid(), contact.Address!, contact.Revision, now);
        var exists = await notifications.ExistsAsync(
            replacement.SchoolId,
            replacement.RecipientUserId,
            replacement.DispatchKey,
            ct
        );
        if (!exists)
        {
            notifications.Add(replacement);
        }
    }

    /// <summary>
    /// Gives the provider only as long as the answers of the owners hold. When that time has run out before the
    /// call, nothing is sent; when it runs out during the call, nobody knows whether the message was accepted.
    /// </summary>
    private async Task<ProviderAnswer> SubmitWithinAsync(
        Notification notification,
        DeliveryAttempt attempt,
        DateTimeOffset submitUntil,
        CancellationToken ct
    )
    {
        var remaining = submitUntil - clock.GetUtcNow();
        if (remaining <= TimeSpan.Zero)
        {
            return new(SubmissionOutcome.RetryableRejection, ErrorCode: AttemptErrorCodes.AdmissionExpiredBeforeSubmit);
        }

        using var admission = CancellationTokenSource.CreateLinkedTokenSource(ct);
        admission.CancelAfter(remaining);
        try
        {
            return await provider.SubmitAsync(notification, attempt, admission.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(SubmissionOutcome.Unknown, ErrorCode: AttemptErrorCodes.SubmissionDeadlineUnknown);
        }
    }

    /// <summary>
    /// Writes what the provider said, unless the notification has moved on meanwhile or the answer is still unknown
    /// for a submission that already is unknown.
    /// </summary>
    private async Task RecordAnswerAsync(WorkItem work, Guid attemptId, ProviderAnswer answer, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginDeliveryTransactionAsync(work.SchoolId, ct);
        var notification = await notifications.FindAsync(work.SchoolId, work.NotificationId, ct);
        var attempt = await notifications.FindLatestAttemptAsync(work.SchoolId, work.NotificationId, ct);
        if (
            notification is null
            || attempt?.AttemptId != attemptId
            || notification.Status is not (NotificationStatus.Sending or NotificationStatus.DeliveryUnknown)
        )
        {
            return;
        }

        var wasUnknown = notification.Status == NotificationStatus.DeliveryUnknown;
        if (wasUnknown && answer.Outcome == SubmissionOutcome.Unknown)
        {
            return;
        }

        var now = await unitOfWork.GetDatabaseTimeAsync(ct);
        notification.Complete(answer.Outcome, now, reconciled: wasUnknown);
        var status = answer.Outcome switch
        {
            SubmissionOutcome.Accepted => AttemptStatus.Accepted,
            SubmissionOutcome.Unknown => AttemptStatus.Unknown,
            _ => AttemptStatus.Rejected,
        };
        attempt.Finish(status, now, answer.MessageId, answer.ErrorCode);
        await transaction.CommitAsync(ct);
    }

    private void RequireFresh(DateTimeOffset validUntil)
    {
        SourceEvidenceRules.RequireFresh(validUntil, clock.GetUtcNow());
    }
}
