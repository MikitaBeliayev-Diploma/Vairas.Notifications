namespace Vairas.Notifications.Business.Interfaces;

/// <summary>
/// The transaction of one school. Row-level security shows only the rows of that school. The API and the workers
/// connect with different database roles, so each has its own way to begin.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Begins a transaction of the API. A writing transaction waits for the other writers of the school; a reading
    /// one does not track what it reads.
    /// </summary>
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(Guid schoolId, bool write, CancellationToken ct);

    /// <summary>
    /// Begins a transaction of a worker, with the database role that may prepare and deliver notifications. It
    /// always waits for the other writers of the school.
    /// </summary>
    Task<IUnitOfWorkTransaction> BeginDeliveryTransactionAsync(Guid schoolId, CancellationToken ct);

    /// <summary>The clock of the database server, which dates every stored change.</summary>
    Task<DateTimeOffset> GetDatabaseTimeAsync(CancellationToken ct);
}
