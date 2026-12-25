namespace Vairas.Notifications.Constants;

/// <summary>Names that are part of the HTTP contract: headers, problem fields and the texts of problem responses.</summary>
public static class ApiConstants
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string CorrelationIdHeader = "X-Correlation-ID";

    public const string ProblemContentType = "application/problem+json";
    public const string ProblemCodeField = "code";
    public const string ProblemCorrelationIdField = "correlationId";

    public const string RequestInvalidTitle = "The request is invalid.";
    public const string RequestNotCompletedTitle = "The request could not be completed.";
    public const string UnexpectedErrorTitle = "An unexpected error occurred.";
    public const string AuthenticationRequiredTitle = "Authentication required.";
    public const string AccessDeniedTitle = "Access denied.";

    /// <summary>How many notifications a list returns when the caller names no limit.</summary>
    public const int DefaultListLimit = 50;

    /// <summary>The environment of the automated tests; like Development, it serves the OpenAPI document.</summary>
    public const string TestingEnvironment = "Testing";
}
