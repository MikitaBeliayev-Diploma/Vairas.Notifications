namespace Vairas.Notifications.Integrations;

/// <summary>Exchanges the refresh token of the sending mailbox for access tokens and keeps the current one.</summary>
public sealed class GmailTokenProvider(IHttpClientFactory factory, IOptions<GmailOptions> options, TimeProvider clock)
    : IGmailTokenProvider,
        IDisposable
{
    /// <summary>A token is not used in its last seconds, and one that lives no longer than that is refused.</summary>
    private const int ExpiryMarginSeconds = 30;

    /// <summary>However long a token lives, the service asks for a new one at least once an hour.</summary>
    private const int LongestCacheSeconds = 3600;

    private readonly SemaphoreSlim gate = new(1, 1);
    private string? token;
    private DateTimeOffset expiresAt;

    public async Task<string> GetAsync(CancellationToken ct)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            throw new ServiceUnavailableException(ErrorMessages.GmailDisabled);
        }

        await gate.WaitAsync(ct);
        try
        {
            if (token is { } current && expiresAt > clock.GetUtcNow().AddSeconds(ExpiryMarginSeconds))
            {
                return current;
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, settings.TokenUrl)
            {
                Content = new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["grant_type"] = "refresh_token",
                        ["client_id"] = settings.ClientId,
                        ["client_secret"] = settings.ClientSecret,
                        ["refresh_token"] = settings.RefreshToken,
                    }
                ),
            };
            using var response = await factory
                .CreateClient(IntegrationConstants.GmailClientName)
                .SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw new ServiceUnavailableException(ErrorMessages.GmailAuthorizationRequired);
            }

            var result = await response.Content.ReadFromJsonAsync<WorkloadTokenResponse>(ct);
            if (
                result is null
                || result.ExpiresIn <= ExpiryMarginSeconds
                || string.IsNullOrWhiteSpace(result.AccessToken)
                || !string.Equals(result.TokenType, SecurityConstants.BearerScheme, StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new ServiceUnavailableException(ErrorMessages.GmailAuthorizationRequired);
            }

            token = result.AccessToken;
            expiresAt = clock.GetUtcNow().AddSeconds(Math.Min(result.ExpiresIn, LongestCacheSeconds));
            return result.AccessToken;
        }
        finally
        {
            gate.Release();
        }
    }

    public void Invalidate()
    {
        Interlocked.Exchange(ref token, null);
    }

    public void Dispose()
    {
        gate.Dispose();
    }
}
