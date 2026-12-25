namespace Vairas.Notifications.Business.Mappings;

public static class NotificationTemplateMappings
{
    public static TemplateDto ToDto(this NotificationTemplate template)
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
}
