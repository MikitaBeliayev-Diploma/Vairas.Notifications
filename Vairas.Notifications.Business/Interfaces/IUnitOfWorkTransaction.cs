namespace Vairas.Notifications.Business.Interfaces;

/// <summary>A started transaction. Disposing it without a commit rolls every change back.</summary>
public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    /// <summary>Saves the changes of the tracked entities and commits.</summary>
    Task CommitAsync(CancellationToken ct);
}
