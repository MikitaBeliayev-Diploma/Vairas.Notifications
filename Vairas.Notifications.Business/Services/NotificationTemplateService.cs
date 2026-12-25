namespace Vairas.Notifications.Business.Services;

/// <summary>
/// Commands and reads of templates. Every command follows the same order, and the order decides which error the
/// client sees: check the arguments and the actor, return the saved answer of a repeated command, check the current
/// state, change it, record the command.
/// </summary>
public sealed class NotificationTemplateService(
    IUnitOfWork unitOfWork,
    INotificationTemplateRepository templates,
    INotificationCommandJournal journal,
    TimeProvider clock
) : INotificationTemplateService
{
    /// <summary>A school with more templates than this cannot list them.</summary>
    private const int MaxTemplates = 500;

    public async Task<IReadOnlyList<TemplateDto>> ListTemplatesAsync(
        Guid schoolId,
        NotificationActor actor,
        CancellationToken ct
    )
    {
        NotificationCommandValidator.RequireId(schoolId);
        actor.RequireAdministratorOf(schoolId);
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, write: false, ct);
        actor.RequireFresh(clock.GetUtcNow());
        // One template more than the limit tells that the school has too many.
        var found = await templates.ListAsync(schoolId, MaxTemplates + 1, ct);
        if (found.Count > MaxTemplates)
        {
            throw new ConflictException(ErrorMessages.TemplateCatalogueLimit);
        }

        return found.Select(x => x.ToDto()).ToArray();
    }

    public async Task<TemplateDto> GetTemplateAsync(
        Guid schoolId,
        Guid templateId,
        NotificationActor actor,
        CancellationToken ct
    )
    {
        NotificationCommandValidator.RequireId(templateId);
        NotificationCommandValidator.RequireId(schoolId);
        actor.RequireAdministratorOf(schoolId);
        await using var transaction = await unitOfWork.BeginTransactionAsync(schoolId, write: false, ct);
        actor.RequireFresh(clock.GetUtcNow());
        return (await FindTemplateAsync(schoolId, templateId, ct)).ToDto();
    }

    public async Task<MutationDto<TemplateDto>> CreateTemplateAsync(
        CreateTemplateCommand command,
        NotificationActor actor,
        CancellationToken ct
    )
    {
        // The ID of the operation becomes the ID of the template, so the command is its own target.
        var context = NotificationCommandValidator.AdmitAdministrator(
            command.SchoolId,
            command.OperationId,
            command.OperationId,
            actor,
            CommandNames.CreateTemplate,
            CommandFingerprint.Compute(command)
        );

        await using var transaction = await unitOfWork.BeginTransactionAsync(command.SchoolId, write: true, ct);
        actor.RequireFresh(clock.GetUtcNow());
        var saved = await journal.FindSavedResultAsync<TemplateDto>(context, ct);
        if (saved is not null)
        {
            return saved;
        }

        var now = await unitOfWork.GetDatabaseTimeAsync(ct);
        var template = NotificationTemplate.Create(
            command.SchoolId,
            command.OperationId,
            command.Type,
            command.SubjectTemplate,
            command.BodyTemplate,
            now,
            command.Audience ?? TemplateAudiences.All
        );
        // The writers of a school run one after another, so no other command can add the same template in between.
        if (await templates.ActiveExistsAsync(command.SchoolId, template.Type, template.Audience, ct))
        {
            throw new ConflictException(ErrorMessages.ActiveTemplateExists);
        }

        templates.Add(template);
        return await CompleteAsync(transaction, context, template, now, ct);
    }

    public async Task<MutationDto<TemplateDto>> UpdateTemplateAsync(
        UpdateTemplateCommand command,
        NotificationActor actor,
        CancellationToken ct
    )
    {
        var context = NotificationCommandValidator.AdmitAdministrator(
            command.SchoolId,
            command.OperationId,
            command.TemplateId,
            actor,
            CommandNames.UpdateTemplate,
            CommandFingerprint.Compute(command)
        );

        await using var transaction = await unitOfWork.BeginTransactionAsync(command.SchoolId, write: true, ct);
        actor.RequireFresh(clock.GetUtcNow());
        var saved = await journal.FindSavedResultAsync<TemplateDto>(context, ct);
        if (saved is not null)
        {
            return saved;
        }

        var now = await unitOfWork.GetDatabaseTimeAsync(ct);
        var template = await FindTemplateAsync(command.SchoolId, command.TemplateId, ct);
        template.Update(command.SubjectTemplate, command.BodyTemplate, command.ExpectedRevision, now);
        return await CompleteAsync(transaction, context, template, now, ct);
    }

    public async Task<MutationDto<TemplateDto>> ArchiveTemplateAsync(
        ArchiveTemplateCommand command,
        NotificationActor actor,
        CancellationToken ct
    )
    {
        var context = NotificationCommandValidator.AdmitAdministrator(
            command.SchoolId,
            command.OperationId,
            command.TemplateId,
            actor,
            CommandNames.ArchiveTemplate,
            CommandFingerprint.Compute(command)
        );

        await using var transaction = await unitOfWork.BeginTransactionAsync(command.SchoolId, write: true, ct);
        actor.RequireFresh(clock.GetUtcNow());
        var saved = await journal.FindSavedResultAsync<TemplateDto>(context, ct);
        if (saved is not null)
        {
            return saved;
        }

        var now = await unitOfWork.GetDatabaseTimeAsync(ct);
        var template = await FindTemplateAsync(command.SchoolId, command.TemplateId, ct);
        template.Archive(command.ExpectedRevision, now);
        return await CompleteAsync(transaction, context, template, now, ct);
    }

    private async Task<NotificationTemplate> FindTemplateAsync(Guid schoolId, Guid templateId, CancellationToken ct)
    {
        return await templates.FindAsync(schoolId, templateId, ct) ?? throw new NotFoundException();
    }

    /// <summary>Checks once more that the actor is still confirmed, records the command and commits.</summary>
    private async Task<MutationDto<TemplateDto>> CompleteAsync(
        IUnitOfWorkTransaction transaction,
        NotificationCommandContext context,
        NotificationTemplate template,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        context.Actor.RequireFresh(clock.GetUtcNow());
        var resource = template.ToDto();
        journal.Record(context, resource, template.Revision, now);
        await transaction.CommitAsync(ct);
        return new(context.OperationId, resource, Replayed: false);
    }
}
