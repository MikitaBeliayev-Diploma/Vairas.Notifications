namespace Vairas.Notifications.Business.Interfaces;

/// <summary>Asks School Management who receives the notifications about a lesson or an assessment.</summary>
public interface IRecipientScopeClient
{
    Task<RecipientScope> GetRecipientsAsync(SourceFact source, CancellationToken ct);
}
