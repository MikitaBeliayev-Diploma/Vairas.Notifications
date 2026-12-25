namespace Vairas.Notifications.Mappings;

public static class NotificationTemplateMappings
{
    public static CreateTemplateCommand ToCommand(this CreateTemplateRequest request, Guid schoolId, Guid operationId)
    {
        return new()
        {
            SchoolId = schoolId,
            OperationId = operationId,
            Type = request.Type,
            SubjectTemplate = request.SubjectTemplate,
            BodyTemplate = request.BodyTemplate,
            Audience = request.Audience,
        };
    }

    public static UpdateTemplateCommand ToCommand(
        this UpdateTemplateRequest request,
        Guid schoolId,
        Guid templateId,
        Guid operationId
    )
    {
        return new()
        {
            SchoolId = schoolId,
            TemplateId = templateId,
            OperationId = operationId,
            SubjectTemplate = request.SubjectTemplate,
            BodyTemplate = request.BodyTemplate,
            ExpectedRevision = request.ExpectedRevision,
        };
    }

    public static ArchiveTemplateCommand ToArchiveTemplateCommand(
        this RevisionRequest request,
        Guid schoolId,
        Guid templateId,
        Guid operationId
    )
    {
        return new()
        {
            SchoolId = schoolId,
            TemplateId = templateId,
            OperationId = operationId,
            ExpectedRevision = request.ExpectedRevision,
        };
    }

    public static TemplateResponse ToResponse(this TemplateDto template)
    {
        return new(
            template.TemplateId,
            template.Type,
            template.SubjectTemplate,
            template.BodyTemplate,
            template.Status,
            template.Revision,
            template.CreatedAt,
            template.UpdatedAt,
            template.Audience
        );
    }

    public static CommandResponse<TemplateResponse> ToResponse(this MutationDto<TemplateDto> mutation)
    {
        return new(mutation.OperationId, mutation.Resource.ToResponse(), mutation.Replayed);
    }
}
