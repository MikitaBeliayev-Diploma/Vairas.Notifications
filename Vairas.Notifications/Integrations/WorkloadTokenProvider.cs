namespace Vairas.Notifications.Integrations;

public sealed class WorkloadTokenProvider(
    IHttpClientFactory factory,
    IOptions<DependencyOptions> options,
    TimeProvider clock
) : IWorkloadTokenProvider, IDisposable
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
        await gate.WaitAsync(ct);
        try
        {
            if (token is not null && expiresAt > clock.GetUtcNow().AddSeconds(ExpiryMarginSeconds))
            {
                return token;
            }

            var settings = options.Value;
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                new Uri(new Uri(settings.AuthBaseUrl), IntegrationConstants.TokenPath)
            )
            {
                Content = new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["grant_type"] = "client_credentials",
                        ["client_id"] = settings.ClientId,
                        ["client_secret"] = settings.ClientSecret,
                        ["scope"] = settings.Scope,
                    }
                ),
            };
            using var response = await factory
                .CreateClient(IntegrationConstants.DependenciesClientName)
                .SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw new ServiceUnavailableException(ErrorMessages.WorkloadTokenUnavailable);
            }

            var result = await response.Content.ReadFromJsonAsync<WorkloadTokenResponse>(ct);
            if (
                result is null
                || string.IsNullOrWhiteSpace(result.AccessToken)
                || !string.Equals(result.TokenType, SecurityConstants.BearerScheme, StringComparison.OrdinalIgnoreCase)
                || result.ExpiresIn <= ExpiryMarginSeconds
            )
            {
                throw new ServiceUnavailableException(ErrorMessages.WorkloadTokenUnavailable);
            }

            token = result.AccessToken;
            expiresAt = clock.GetUtcNow().AddSeconds(Math.Min(result.ExpiresIn, LongestCacheSeconds));
            return token;
        }
        catch (Exception e)
            when (e is HttpRequestException or JsonException
                || e is OperationCanceledException && !ct.IsCancellationRequested
            )
        {
            throw new ServiceUnavailableException(ErrorMessages.WorkloadTokenUnavailable, e);
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose()
    {
        gate.Dispose();
    }
}
