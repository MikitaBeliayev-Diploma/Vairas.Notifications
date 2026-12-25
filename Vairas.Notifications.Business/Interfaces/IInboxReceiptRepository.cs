namespace Vairas.Notifications.Business.Interfaces;

public interface IInboxReceiptRepository
{
    Task<InboxReceipt?> FindAsync(Guid schoolId, string producer, Guid eventId, CancellationToken ct);
    void Add(InboxReceipt receipt);
}
