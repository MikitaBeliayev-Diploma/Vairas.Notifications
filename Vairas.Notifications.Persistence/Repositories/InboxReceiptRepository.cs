namespace Vairas.Notifications.Persistence.Repositories;

public sealed class InboxReceiptRepository(NotificationDbContext db) : IInboxReceiptRepository
{
    public Task<InboxReceipt?> FindAsync(Guid schoolId, string producer, Guid eventId, CancellationToken ct)
    {
        return db.InboxReceipts.SingleOrDefaultAsync(
            x => x.SchoolId == schoolId && x.Producer == producer && x.EventId == eventId,
            ct
        );
    }

    public void Add(InboxReceipt receipt)
    {
        db.InboxReceipts.Add(receipt);
    }
}
