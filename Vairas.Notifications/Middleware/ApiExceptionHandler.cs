namespace Vairas.Notifications.Middleware;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        // A client that went away is not a server failure; there is nobody to answer.
        if (exception is OperationCanceledException && http.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("Request canceled by the client");
            return true;
        }

        var (status, code, title) = exception switch
        {
            VairasBaseException e => (e.ToStatusCode(), e.ToErrorCode(), e.Message),
            BadHttpRequestException e => (
                e.StatusCode,
                ApiErrorCodes.InvalidHttpRequest,
                ApiConstants.RequestInvalidTitle
            ),
            _ => (
                StatusCodes.Status500InternalServerError,
                ApiErrorCodes.InternalError,
                ApiConstants.UnexpectedErrorTitle
            ),
        };
        // The whole exception goes to the log; the client only ever sees the status, the code and the title.
        logger.Log(
            status >= 500 ? LogLevel.Error : LogLevel.Warning,
            exception,
            "Request failed: {Code}, correlation {CorrelationId}",
            code,
            CorrelationMiddleware.GetId(http)
        );
        await http.WriteProblemAsync(status, code, title, ct);
        return true;
    }
}
