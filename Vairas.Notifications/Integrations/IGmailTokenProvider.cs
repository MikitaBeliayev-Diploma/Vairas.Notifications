namespace Vairas.Notifications.Integrations;

public interface IGmailTokenProvider
{
    Task<string> GetAsync(CancellationToken ct);

    /// <summary>Forgets the token the provider has refused, so that the next call asks for a new one.</summary>
    void Invalidate();
}
