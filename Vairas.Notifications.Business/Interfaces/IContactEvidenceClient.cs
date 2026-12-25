namespace Vairas.Notifications.Business.Interfaces;

/// <summary>Asks User Management and Authentication whether a user may be written to and at which address.</summary>
public interface IContactEvidenceClient
{
    Task<ContactEvidence> GetContactAsync(Guid userId, CancellationToken ct);
}
