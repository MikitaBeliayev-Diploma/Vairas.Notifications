namespace Vairas.Notifications.Controllers.Notifications;

[Authorize, Route("api/v1/schools/{schoolId:guid}")]
public sealed class NotificationsController(
    INotificationTemplateService templates,
    INotificationService notifications,
    INotificationActorFactory actors
) : VairasApiBaseController
{
    /// <summary>List school templates under current school administrator authority.</summary>
    [HttpGet("notification-templates", Name = "getNotificationTemplates")]
    public async Task<ActionResult<IReadOnlyList<TemplateResponse>>> ListTemplates(Guid schoolId, CancellationToken ct)
    {
        var actor = await actors.CreateAsync(HttpContext, schoolId, administrator: true, ct);
        var found = await templates.ListTemplatesAsync(schoolId, actor, ct);
        return Ok(found.Select(x => x.ToResponse()).ToArray());
    }

    /// <summary>Read one school template.</summary>
    [HttpGet("notification-templates/{templateId:guid}", Name = "getNotificationTemplate")]
    public async Task<ActionResult<TemplateResponse>> GetTemplate(Guid schoolId, Guid templateId, CancellationToken ct)
    {
        var actor = await actors.CreateAsync(HttpContext, schoolId, administrator: true, ct);
        var template = await templates.GetTemplateAsync(schoolId, templateId, actor, ct);
        return Ok(template.ToResponse());
    }

    /// <summary>Create an active template. One active template per school and type.</summary>
    [HttpPost("notification-templates", Name = "createNotificationTemplate")]
    [ProducesResponseType<CommandResponse<TemplateResponse>>(201)]
    [ProducesResponseType<CommandResponse<TemplateResponse>>(200)]
    public async Task<ActionResult<CommandResponse<TemplateResponse>>> CreateTemplate(
        Guid schoolId,
        CreateTemplateRequest request,
        [FromHeader(Name = ApiConstants.IdempotencyKeyHeader)] Guid operation,
        CancellationToken ct
    )
    {
        var actor = await actors.CreateAsync(HttpContext, schoolId, administrator: true, ct);
        var answer = await templates.CreateTemplateAsync(request.ToCommand(schoolId, operation), actor, ct);
        var response = answer.ToResponse();
        // A command that created a template answers 201; its repetition returns the saved answer with 200.
        return answer.Replayed
            ? Ok(response)
            : CreatedAtAction(
                nameof(GetTemplate),
                new { schoolId, templateId = response.Resource.TemplateId },
                response
            );
    }

    /// <summary>Update template content with its expected revision.</summary>
    [HttpPut("notification-templates/{templateId:guid}", Name = "updateNotificationTemplate")]
    public async Task<ActionResult<CommandResponse<TemplateResponse>>> UpdateTemplate(
        Guid schoolId,
        Guid templateId,
        UpdateTemplateRequest request,
        [FromHeader(Name = ApiConstants.IdempotencyKeyHeader)] Guid operation,
        CancellationToken ct
    )
    {
        var actor = await actors.CreateAsync(HttpContext, schoolId, administrator: true, ct);
        var command = request.ToCommand(schoolId, templateId, operation);
        var answer = await templates.UpdateTemplateAsync(command, actor, ct);
        return Ok(answer.ToResponse());
    }

    /// <summary>Archive an active template without changing historical notifications.</summary>
    [HttpPost("notification-templates/{templateId:guid}/archive", Name = "archiveNotificationTemplate")]
    public async Task<ActionResult<CommandResponse<TemplateResponse>>> ArchiveTemplate(
        Guid schoolId,
        Guid templateId,
        RevisionRequest request,
        [FromHeader(Name = ApiConstants.IdempotencyKeyHeader)] Guid operation,
        CancellationToken ct
    )
    {
        var actor = await actors.CreateAsync(HttpContext, schoolId, administrator: true, ct);
        var command = request.ToArchiveTemplateCommand(schoolId, templateId, operation);
        var answer = await templates.ArchiveTemplateAsync(command, actor, ct);
        return Ok(answer.ToResponse());
    }

    /// <summary>List the school's recent notifications with their delivery state, newest first; no text and no address.</summary>
    [HttpGet("notifications", Name = "listNotifications")]
    public async Task<ActionResult<IReadOnlyList<NotificationListItemResponse>>> ListNotifications(
        Guid schoolId,
        int? limit,
        DateTimeOffset? before,
        CancellationToken ct
    )
    {
        var actor = await actors.CreateAsync(HttpContext, schoolId, administrator: true, ct);
        var found = await notifications.ListNotificationsAsync(
            schoolId,
            limit ?? ApiConstants.DefaultListLimit,
            before,
            actor,
            ct
        );
        return Ok(found.Select(x => x.ToResponse()).ToArray());
    }

    /// <summary>Read status as the recipient or a current school administrator.</summary>
    [HttpGet("notifications/{notificationId:guid}", Name = "getNotificationStatus")]
    public async Task<ActionResult<NotificationStatusResponse>> GetStatus(
        Guid schoolId,
        Guid notificationId,
        CancellationToken ct
    )
    {
        var actor = await actors.CreateAsync(HttpContext, schoolId, administrator: false, ct);
        var status = await notifications.GetStatusAsync(schoolId, notificationId, actor, ct);
        return Ok(status.ToResponse());
    }

    /// <summary>Cancel a Pending notification. Sending and DeliveryUnknown cannot be recalled.</summary>
    [HttpPost("notifications/{notificationId:guid}/cancel", Name = "cancelPendingNotification")]
    public async Task<ActionResult<CommandResponse<NotificationStatusResponse>>> Cancel(
        Guid schoolId,
        Guid notificationId,
        RevisionRequest request,
        [FromHeader(Name = ApiConstants.IdempotencyKeyHeader)] Guid operation,
        CancellationToken ct
    )
    {
        var actor = await actors.CreateAsync(HttpContext, schoolId, administrator: true, ct);
        var command = request.ToCancelNotificationCommand(schoolId, notificationId, operation);
        var answer = await notifications.CancelNotificationAsync(command, actor, ct);
        return Ok(answer.ToResponse());
    }
}
