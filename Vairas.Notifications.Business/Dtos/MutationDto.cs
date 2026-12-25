namespace Vairas.Notifications.Business.Dtos;

/// <summary>The result of a command: the changed resource, or the saved one when the command was repeated.</summary>
public sealed record MutationDto<TResource>(Guid OperationId, TResource Resource, bool Replayed);
