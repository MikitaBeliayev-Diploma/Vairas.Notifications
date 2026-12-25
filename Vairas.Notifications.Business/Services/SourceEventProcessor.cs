namespace Vairas.Notifications.Business.Services;

/// <summary>
/// Handles a message in three steps. First it asks the inbox whether the message was handled before. Then, with no
/// transaction open, it asks the owners for the current state of the source, its recipients and their contacts.
/// Last, in one transaction, it withdraws the notifications the change made obsolete, prepares the new ones and
/// writes the inbox receipt.
/// </summary>
public sealed class SourceEventProcessor(
    IUnitOfWork unitOfWork,
    IInboxReceiptRepository inbox,
    INotificationTemplateRepository templates,
    INotificationRepository notifications,
    ISourceFactClient sources,
    IRecipientScopeClient recipients,
    IContactEvidenceClient contactEvidence,
    INotificationComposer composer,
    DeliveryOptions options,
    TimeProvider clock
) : ISourceEventProcessor
{
    /// <summary>The answers of the owners are used for this long after the first question.</summary>
    private const int AdmissionSeconds = 30;

    /// <summary>Contacts are asked for in groups of this size, so a large lesson does not flood the owners.</summary>
    private const int ContactBatchSize = 16;

    public async Task ProcessAsync(SourceMessage message, CancellationToken ct)
    {
        var hash = SourceMessagePolicy.ValidateAndHash(message);
        var context = SourceMessagePolicy.ContextOf(message.Producer);
        await using (await unitOfWork.BeginDeliveryTransactionAsync(message.SchoolId, ct))
        {
            if (await IsRepetitionAsync(message, context, hash, ct))
            {
                return;
            }
        }

        var admittedUntil = clock.GetUtcNow().AddSeconds(AdmissionSeconds);
        var source = await sources.FindSourceAsync(message.Producer, message.SchoolId, message.SourceId, ct);
        if (source is not null)
        {
            SourceEvidenceRules.RequireBoundTo(source, message.SchoolId, message.SourceId, message.Producer);
            if (source.Revision < message.SourceRevision)
            {
                throw new ServiceUnavailableException(ErrorMessages.SourceBehindEvent);
            }
        }

        // A source that is gone or has already moved on makes the message stale: it only withdraws notifications.
        var current = source is not null && source.Revision == message.SourceRevision ? source : null;
        var scope = current is null ? null : await recipients.GetRecipientsAsync(current, ct);
        var contacts = new List<ContactEvidence>();
        if (scope is not null)
        {
            SourceEvidenceRules.RequireValidScope(current!, scope, options.MaxRecipients, clock.GetUtcNow());
            foreach (var batch in scope.UserIds.Chunk(ContactBatchSize))
            {
                contacts.AddRange(await Task.WhenAll(batch.Select(x => contactEvidence.GetContactAsync(x, ct))));
            }
        }

        await using var transaction = await unitOfWork.BeginDeliveryTransactionAsync(message.SchoolId, ct);
        if (await IsRepetitionAsync(message, context, hash, ct))
        {
            return;
        }

        var now = await unitOfWork.GetDatabaseTimeAsync(ct);
        await CancelObsoleteAsync(message, context, source, now, ct);
        if (current is null || scope is null)
        {
            inbox.Add(NewReceipt(message, context, hash, InboxOutcome.Ignored, OutcomeCodes.StaleOrRemovedSource, now));
            await transaction.CommitAsync(ct);
            return;
        }

        RequireFresh(admittedUntil);
        RequireFresh(scope.ValidUntil);
        var type = SourceEvidenceRules.NotificationTypeFor(current, message.EventType);
        if (type is not null)
        {
            await PrepareAsync(message, current, scope, contacts, type.Value, now, ct);
        }

        RequireFresh(admittedUntil);
        RequireFresh(scope.ValidUntil);
        foreach (var contact in contacts)
        {
            RequireFresh(contact.ValidUntil);
        }

        var code = type is null ? OutcomeCodes.Invalidated : OutcomeCodes.Prepared;
        inbox.Add(NewReceipt(message, context, hash, InboxOutcome.Applied, code, now));
        await transaction.CommitAsync(ct);
    }

    /// <summary>A message that was handled before changes nothing; the same ID with other content is refused.</summary>
    private async Task<bool> IsRepetitionAsync(SourceMessage message, string context, string hash, CancellationToken ct)
    {
        var receipt = await inbox.FindAsync(message.SchoolId, context, message.EventId, ct);
        if (receipt is null)
        {
            return false;
        }

        if (receipt.PayloadHash != hash)
        {
            throw new ConflictException(ErrorMessages.EventIdReused);
        }

        return true;
    }

    /// <summary>
    /// Cancels the waiting notifications about earlier revisions of the source, or all of them when the source is
    /// gone or no longer calls for any notification.
    /// </summary>
    private async Task CancelObsoleteAsync(
        SourceMessage message,
        string context,
        SourceFact? source,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var all = source is null || !SourceEvidenceRules.IsCurrent(source);
        var pending = await notifications.ListPendingOfSourceAsync(message.SchoolId, context, message.SourceId, ct);
        foreach (var notification in pending)
        {
            if (all || notification.SourceRevision < source!.Revision)
            {
                // The time of a change never goes backwards, also when the clock of the database lags behind.
                notification.Cancel(notification.Revision, now > notification.UpdatedAt ? now : notification.UpdatedAt);
            }
        }
    }

    private async Task PrepareAsync(
        SourceMessage message,
        SourceFact source,
        RecipientScope scope,
        List<ContactEvidence> contacts,
        NotificationType type,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var active = await templates.ListActiveAsync(message.SchoolId, ct);
        var remind = source.Kind == SourceKinds.Lesson && source.Status == SourceStatuses.Scheduled;
        foreach (var contact in contacts.Where(x => x.Eligible))
        {
            SourceEvidenceRules.RequireValidContact(contact, scope.UserIds, clock.GetUtcNow());
            await AddIfNewAsync(
                composer.Compose(message, source, scope, contact, type, active, now, reminder: false),
                ct
            );
            if (remind)
            {
                await AddIfNewAsync(
                    composer.Compose(
                        message,
                        source,
                        scope,
                        contact,
                        NotificationType.LessonReminder,
                        active,
                        now,
                        reminder: true
                    ),
                    ct
                );
            }
        }
    }

    /// <summary>The same message for the same recipient is prepared once, however often the event arrives.</summary>
    private async Task AddIfNewAsync(Notification? notification, CancellationToken ct)
    {
        if (
            notification is not null
            && !await notifications.ExistsAsync(
                notification.SchoolId,
                notification.RecipientUserId,
                notification.DispatchKey,
                ct
            )
        )
        {
            notifications.Add(notification);
        }
    }

    private void RequireFresh(DateTimeOffset validUntil)
    {
        SourceEvidenceRules.RequireFresh(validUntil, clock.GetUtcNow());
    }

    private static InboxReceipt NewReceipt(
        SourceMessage message,
        string context,
        string hash,
        InboxOutcome outcome,
        string code,
        DateTimeOffset now
    )
    {
        return new()
        {
            SchoolId = message.SchoolId,
            Producer = context,
            EventId = message.EventId,
            PayloadHash = hash,
            SourceId = message.SourceId,
            SourceRevision = message.SourceRevision,
            Outcome = outcome,
            OutcomeCode = code,
            ReceivedAt = now,
            ProcessedAt = now,
        };
    }
}
