namespace Vairas.Notifications.Business.Services;

public sealed class NotificationCommandJournal(IOperationReceiptRepository receipts) : INotificationCommandJournal
{
    public async Task<MutationDto<TResource>?> FindSavedResultAsync<TResource>(
        NotificationCommandContext command,
        CancellationToken ct
    )
    {
        var receipt = await receipts.FindAsync(command.SchoolId, command.OperationId, ct);
        if (receipt is null)
        {
            return null;
        }

        if (
            receipt.ActorUserId != command.Actor.UserId
            || receipt.CommandName != command.CommandName
            || receipt.TargetId != command.TargetId
            || receipt.RequestHash != command.Fingerprint
        )
        {
            throw new ConflictException(ErrorMessages.IdempotencyKeyReused);
        }

        return receipt.ToReplayedDto<TResource>();
    }

    public void Record<TResource>(
        NotificationCommandContext command,
        TResource resource,
        long resultingRevision,
        DateTimeOffset now
    )
    {
        receipts.Add(
            new OperationReceipt
            {
                SchoolId = command.SchoolId,
                OperationId = command.OperationId,
                ActorUserId = command.Actor.UserId,
                CommandName = command.CommandName,
                TargetId = command.TargetId,
                RequestHash = command.Fingerprint,
                AuthorityBasis = command.Actor.AuthorityBasis,
                OutcomeCode = OutcomeCodes.Ok,
                ResultingRevision = resultingRevision,
                RecordedAt = now,
                ResponseJson = JsonSerializer.Serialize(resource, StoredJson.Options),
            }
        );
    }
}
