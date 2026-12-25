namespace Vairas.Notifications.Persistence.Repositories;

public sealed class OperationReceiptRepository(NotificationDbContext db) : IOperationReceiptRepository
{
    public Task<OperationReceipt?> FindAsync(Guid schoolId, Guid operationId, CancellationToken ct)
    {
        return db.OperationReceipts.SingleOrDefaultAsync(
            x => x.SchoolId == schoolId && x.OperationId == operationId,
            ct
        );
    }

    public void Add(OperationReceipt receipt)
    {
        db.OperationReceipts.Add(receipt);
    }
}
