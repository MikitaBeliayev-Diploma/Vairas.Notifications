namespace Vairas.Notifications.Utils;

public static class HttpContextExtensions
{
    /// <summary>
    /// Writes a problem response in the one format the service uses. Needed outside the exception handler too:
    /// authentication challenges and bare status codes never pass through an exception.
    /// </summary>
    public static async Task WriteProblemAsync(
        this HttpContext http,
        int status,
        string code,
        string title,
        CancellationToken ct = default
    )
    {
        http.Response.StatusCode = status;
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Instance = http.Request.Path,
        };
        problem.Extensions[ApiConstants.ProblemCodeField] = code;
        problem.Extensions[ApiConstants.ProblemCorrelationIdField] = CorrelationMiddleware.GetId(http);
        await http.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: ApiConstants.ProblemContentType,
            cancellationToken: ct
        );
    }
}
