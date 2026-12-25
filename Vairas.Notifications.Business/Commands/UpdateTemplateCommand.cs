namespace Vairas.Notifications.Business.Commands;

/// <summary>Replaces the wording of a template at the expected revision.</summary>
public sealed record UpdateTemplateCommand
{
    public required Guid SchoolId { get; init; }
    public required Guid TemplateId { get; init; }
    public required Guid OperationId { get; init; }
    public required string SubjectTemplate { get; init; }
    public required string BodyTemplate { get; init; }
    public required long ExpectedRevision { get; init; }
}
