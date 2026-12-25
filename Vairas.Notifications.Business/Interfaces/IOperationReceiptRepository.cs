namespace Vairas.Notifications.Business.Interfaces;

public interface IOperationReceiptRepository
{
    Task<OperationReceipt?> FindAsync(Guid schoolId, Guid operationId, CancellationToken ct);
    void Add(OperationReceipt receipt);
}
