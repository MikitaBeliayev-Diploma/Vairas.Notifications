namespace Vairas.Notifications.Middleware;

public sealed class CorrelationMiddleware(RequestDelegate next)
{
    /// <summary>Under this name the ID is kept for the request and written to the log scope.</summary>
    public const string ItemKey = "CorrelationId";

    private const string NoStore = "no-store";

    /// <summary>A longer ID from a client is not taken over; the service makes its own.</summary>
    private const int LongestSuppliedId = 128;

    public static string GetId(HttpContext http)
    {
        return (string?)http.Items[ItemKey] ?? http.TraceIdentifier;
    }

    public async Task InvokeAsync(HttpContext http, ILogger<CorrelationMiddleware> logger)
    {
        var supplied = http.Request.Headers[ApiConstants.CorrelationIdHeader].ToString();
        var id =
            supplied.Length is > 0 and <= LongestSuppliedId
            && supplied.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
                ? supplied
                : Guid.NewGuid().ToString("D");
        http.Items[ItemKey] = id;
        http.Response.OnStarting(() =>
        {
            http.Response.Headers[ApiConstants.CorrelationIdHeader] = id;
            http.Response.Headers.CacheControl = NoStore;
            return Task.CompletedTask;
        });
        using (logger.BeginScope(new Dictionary<string, object> { [ItemKey] = id }))
        {
            await next(http);
        }
    }
}
