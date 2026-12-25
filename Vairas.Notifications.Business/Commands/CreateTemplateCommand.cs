namespace Vairas.Notifications.Business.Commands;

/// <summary>Creates an active template of a school. The ID of the operation becomes the ID of the template.</summary>
public sealed record CreateTemplateCommand
{
    public required Guid SchoolId { get; init; }
    public required Guid OperationId { get; init; }
    public required NotificationType Type { get; init; }
    public required string SubjectTemplate { get; init; }
    public required string BodyTemplate { get; init; }

    /// <summary>All, Student or Teacher; when it is not given the template is for everybody.</summary>
    public string? Audience { get; init; }
}
