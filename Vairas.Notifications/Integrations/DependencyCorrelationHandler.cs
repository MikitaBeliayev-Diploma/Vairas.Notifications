namespace Vairas.Notifications.Integrations;

/// <summary>Propagates the normalized current request ID, including OAuth token requests.</summary>
public sealed class DependencyCorrelationHandler(IHttpContextAccessor contexts) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        // Factory handlers are pooled; resolve the current context only when sending.
        // Replace stale request headers without modifying shared DefaultRequestHeaders.
        request.Headers.Remove(ApiConstants.CorrelationIdHeader);
        if (contexts.HttpContext is { } context)
        {
            request.Headers.TryAddWithoutValidation(
                ApiConstants.CorrelationIdHeader,
                CorrelationMiddleware.GetId(context)
            );
        }
        // A worker has no request; the ID of the event that caused the work travels with the activity.
        else if (Activity.Current?.GetBaggageItem(BaggageKeys.CorrelationId) is string correlationId)
        {
            request.Headers.TryAddWithoutValidation(ApiConstants.CorrelationIdHeader, correlationId);
        }

        return base.SendAsync(request, ct);
    }
}
