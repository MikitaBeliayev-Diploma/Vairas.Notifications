namespace Vairas.Notifications.Integrations;

/// <summary>
/// Base of the typed clients that call another Vairas service: sends JSON with a bearer token and turns every
/// transport failure into <see cref="ServiceUnavailableException"/>, so callers never see HTTP details.
/// <para>
/// There are two kinds of calls. A call about the caller (<c>GetAsync</c>, <c>PostAsync</c>,
/// <c>FindVisibleAsync</c>) may be refused, and a refusal means that the caller has no access. A call about a fact
/// (<c>GetFactAsync</c>, <c>PostFactAsync</c>, <c>FindFactAsync</c>) is made as this service, which is always
/// allowed to ask; a refusal there is a fault and reads as "unavailable".
/// </para>
/// </summary>
public abstract class DependencyClient(HttpClient http, IWorkloadTokenProvider tokens)
{
    /// <summary>
    /// Reads a resource the caller must be allowed to see. With <paramref name="userToken"/> the call is made as
    /// that user instead of as this service.
    /// </summary>
    protected Task<TResponse> GetAsync<TResponse>(
        string baseUrl,
        string path,
        CancellationToken ct,
        string? userToken = null
    )
    {
        return ExchangeAsync(
            baseUrl,
            path,
            null,
            userToken,
            (response, token) => ReadPermittedAsync<TResponse>(response, userToken is not null, token),
            ct
        );
    }

    protected Task<TResponse> PostAsync<TResponse>(string baseUrl, string path, object body, CancellationToken ct)
    {
        return ExchangeAsync(
            baseUrl,
            path,
            body,
            null,
            (response, token) => ReadPermittedAsync<TResponse>(response, asUser: false, token),
            ct
        );
    }

    /// <summary>Reads a resource as the user; a user who may not see it gets <c>null</c>, not an error.</summary>
    protected Task<TResponse?> FindVisibleAsync<TResponse>(
        string baseUrl,
        string path,
        string userToken,
        CancellationToken ct
    )
        where TResponse : class
    {
        return ExchangeAsync(
            baseUrl,
            path,
            null,
            userToken,
            async (response, token) =>
                response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound
                    ? null
                    : await ReadAsync<TResponse>(response, token),
            ct
        );
    }

    protected Task<TResponse> GetFactAsync<TResponse>(string baseUrl, string path, CancellationToken ct)
    {
        return ExchangeAsync(baseUrl, path, null, null, ReadAsync<TResponse>, ct);
    }

    protected Task<TResponse> PostFactAsync<TResponse>(string baseUrl, string path, object body, CancellationToken ct)
    {
        return ExchangeAsync(baseUrl, path, body, null, ReadAsync<TResponse>, ct);
    }

    /// <summary>
    /// Reads a fact that may no longer exist. Only an owner that says so itself is believed: a bare 404 may as well
    /// come from a wrong address or a proxy, and treating it as "removed" would cancel notifications by mistake.
    /// </summary>
    protected Task<TResponse?> FindFactAsync<TResponse>(string baseUrl, string path, CancellationToken ct)
        where TResponse : class
    {
        return ExchangeAsync(
            baseUrl,
            path,
            null,
            null,
            async (response, token) =>
                response.StatusCode == HttpStatusCode.NotFound && await SaysMissingAsync(response, token)
                    ? null
                    : await ReadAsync<TResponse>(response, token),
            ct
        );
    }

    /// <summary>Fills the placeholders of a route with identifiers, whatever the culture of the thread.</summary>
    protected static string Route(string format, params object[] identifiers)
    {
        return string.Format(CultureInfo.InvariantCulture, format, identifiers);
    }

    private async Task<TResult> ExchangeAsync<TResult>(
        string baseUrl,
        string path,
        object? body,
        string? userToken,
        Func<HttpResponseMessage, CancellationToken, Task<TResult>> read,
        CancellationToken ct
    )
    {
        try
        {
            using var request = new HttpRequestMessage(
                body is null ? HttpMethod.Get : HttpMethod.Post,
                new Uri(new Uri(baseUrl), path)
            );
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, body.GetType(), options: StoredJson.Options);
            }

            request.Headers.Authorization = new AuthenticationHeaderValue(
                SecurityConstants.BearerScheme,
                userToken ?? await tokens.GetAsync(ct)
            );
            using var response = await http.SendAsync(request, ct);
            return await read(response, ct);
        }
        catch (Exception e)
            when (e is HttpRequestException or JsonException
                || e is OperationCanceledException && !ct.IsCancellationRequested
            )
        {
            throw new ServiceUnavailableException(ErrorMessages.DependencyUnavailable, e);
        }
    }

    private static Task<TResponse> ReadPermittedAsync<TResponse>(
        HttpResponseMessage response,
        bool asUser,
        CancellationToken ct
    )
    {
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            throw new ForbiddenException();
        }

        // A rejected user token means the user must sign in again. A rejected workload token is a fault of this
        // service and reads as "unavailable".
        if (response.StatusCode == HttpStatusCode.Unauthorized && asUser)
        {
            throw new UnauthorizedException(ErrorMessages.SessionInvalid);
        }

        return ReadAsync<TResponse>(response, ct);
    }

    private static async Task<TResponse> ReadAsync<TResponse>(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new ServiceUnavailableException();
        }

        return await response.Content.ReadFromJsonAsync<TResponse>(StoredJson.Options, ct)
            ?? throw new ServiceUnavailableException();
    }

    private static async Task<bool> SaysMissingAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<ProblemCodeResponse>(StoredJson.Options, ct);
            return problem?.Code == IntegrationConstants.MissingResourceCode;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
