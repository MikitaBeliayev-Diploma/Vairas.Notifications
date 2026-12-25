namespace Vairas.Notifications.Constants;

/// <summary>
/// Machine-readable codes returned in the <c>code</c> field of a problem response. A code is chosen from the type
/// of the failure (see <c>ExceptionExtensions</c>); no other layer knows these values.
/// </summary>
public static class ApiErrorCodes
{
    public const string AccessDenied = "ACCESS_DENIED";
    public const string AuthenticationRequired = "AUTHENTICATION_REQUIRED";
    public const string BusinessRuleRejected = "BUSINESS_RULE_REJECTED";
    public const string DependencyUnavailable = "DEPENDENCY_UNAVAILABLE";
    public const string HttpError = "HTTP_ERROR";
    public const string InternalError = "INTERNAL_ERROR";
    public const string InvalidHttpRequest = "INVALID_HTTP_REQUEST";
    public const string NotFound = "NOT_FOUND";
    public const string ResourceConflict = "RESOURCE_CONFLICT";
    public const string ValidationFailed = "VALIDATION_FAILED";
}
