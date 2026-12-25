namespace Vairas.Notifications.Business.Commands;

/// <summary>Takes a template out of use at the expected revision.</summary>
public sealed record ArchiveTemplateCommand
{
    public required Guid SchoolId { get; init; }
    public required Guid TemplateId { get; init; }
    public required Guid OperationId { get; init; }
    public required long ExpectedRevision { get; init; }
}
