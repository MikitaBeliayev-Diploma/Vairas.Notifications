namespace Vairas.Notifications.Business.Services;

/// <summary>What a user may see and do with prepared notifications: list them, read a delivery state, cancel.</summary>
public sealed class NotificationService(
    IUnitOfWork unitOfWork,
    INotificationRepository notifications,
    INotificationCommandJournal journal,
    TimeProvider clock
) : INotificationService
{
    private const int MaxPageSize = 100;

    public async Task<IReadOnlyList<NotificationListItemDto>> ListNotificationsAsync(
        Guid schoolId,
        int limit,
        DateTimeOffset? before,
        NotificationActor actor,
        CancellationToken ct
    )
    {
        if (limit is < 1 or > MaxPageSize)
        {
            throw new BadRequestException();
        }

        NotificationCommandValidator.RequireId(schoolId);
        actor.RequireAdministratorOf(schoolId);
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, write: false, ct);
        actor.RequireFresh(clock.GetUtcNow());
        var found = await notifications.ListAsync(schoolId, limit, before, ct);
        return found.Select(x => x.ToListItemDto()).ToArray();
    }

    public async Task<NotificationStatusDto> GetStatusAsync(
        Guid schoolId,
        Guid notificationId,
        NotificationActor actor,
        CancellationToken ct
    )
    {
        NotificationCommandValidator.RequireId(notificationId);
        NotificationCommandValidator.RequireId(schoolId);
        actor.RequireMemberOf(schoolId);
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, write: false, ct);
        actor.RequireFresh(clock.GetUtcNow());
        var notification = await FindNotificationAsync(schoolId, notificationId, ct);
        // A notification of somebody else is hidden, not refused: the caller must not learn that it exists.
        if (!actor.Administrator && notification.RecipientUserId != actor.UserId)
        {
            throw new NotFoundException();
        }

        return notification.ToStatusDto();
    }

    public async Task<MutationDto<NotificationStatusDto>> CancelNotificationAsync(
        CancelNotificationCommand command,
        NotificationActor actor,
        CancellationToken ct
    )
    {
        var context = NotificationCommandValidator.AdmitAdministrator(
            command.SchoolId,
            command.OperationId,
            command.NotificationId,
            actor,
            CommandNames.CancelPendingNotification,
            CommandFingerprint.Compute(command)
        );

        await using var transaction = await unitOfWork.BeginTransactionAsync(command.SchoolId, write: true, ct);
        actor.RequireFresh(clock.GetUtcNow());
        var saved = await journal.FindSavedResultAsync<NotificationStatusDto>(context, ct);
        if (saved is not null)
        {
            return saved;
        }

        var now = await unitOfWork.GetDatabaseTimeAsync(ct);
        var notification = await FindNotificationAsync(command.SchoolId, command.NotificationId, ct);
        notification.Cancel(command.ExpectedRevision, now);

        actor.RequireFresh(clock.GetUtcNow());
        var resource = notification.ToStatusDto();
        journal.Record(context, resource, notification.Revision, now);
        await transaction.CommitAsync(ct);
        return new(context.OperationId, resource, Replayed: false);
    }

    private async Task<Notification> FindNotificationAsync(Guid schoolId, Guid notificationId, CancellationToken ct)
    {
        return await notifications.FindAsync(schoolId, notificationId, ct) ?? throw new NotFoundException();
    }
}
