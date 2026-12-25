namespace Vairas.Notifications.Integrations;

public interface IWorkloadTokenProvider
{
    Task<string> GetAsync(CancellationToken ct);
}
