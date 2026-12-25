namespace Vairas.Notifications.Mappings;

public static class NotificationMappings
{
    public static CancelNotificationCommand ToCancelNotificationCommand(
        this RevisionRequest request,
        Guid schoolId,
        Guid notificationId,
        Guid operationId
    )
    {
        return new()
        {
            SchoolId = schoolId,
            NotificationId = notificationId,
            OperationId = operationId,
            ExpectedRevision = request.ExpectedRevision,
        };
    }

    public static NotificationStatusResponse ToResponse(this NotificationStatusDto status)
    {
        return new(status.NotificationId, status.Status, status.Revision);
    }

    public static NotificationListItemResponse ToResponse(this NotificationListItemDto item)
    {
        return new(
            item.NotificationId,
            item.Type,
            item.RecipientUserId,
            item.Status,
            item.AttemptCount,
            item.ScheduledAt,
            item.SentAt,
            item.FailureCode,
            item.UpdatedAt
        );
    }

    public static CommandResponse<NotificationStatusResponse> ToResponse(
        this MutationDto<NotificationStatusDto> mutation
    )
    {
        return new(mutation.OperationId, mutation.Resource.ToResponse(), mutation.Replayed);
    }
}
