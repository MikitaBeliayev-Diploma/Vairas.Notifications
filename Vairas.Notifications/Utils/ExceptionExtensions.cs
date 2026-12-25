namespace Vairas.Notifications.Utils;

/// <summary>What an expected error means over HTTP. One status and one code per exception type; the message says what exactly happened.</summary>
public static class ExceptionExtensions
{
    public static int ToStatusCode(this VairasBaseException exception)
    {
        return exception switch
        {
            BadRequestException => StatusCodes.Status400BadRequest,
            UnauthorizedException => StatusCodes.Status401Unauthorized,
            ForbiddenException => StatusCodes.Status403Forbidden,
            NotFoundException => StatusCodes.Status404NotFound,
            ConflictException => StatusCodes.Status409Conflict,
            UnprocessableEntityException => StatusCodes.Status422UnprocessableEntity,
            ServiceUnavailableException => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError,
        };
    }

    public static string ToErrorCode(this VairasBaseException exception)
    {
        return exception switch
        {
            BadRequestException => ApiErrorCodes.ValidationFailed,
            UnauthorizedException => ApiErrorCodes.AuthenticationRequired,
            ForbiddenException => ApiErrorCodes.AccessDenied,
            NotFoundException => ApiErrorCodes.NotFound,
            ConflictException => ApiErrorCodes.ResourceConflict,
            UnprocessableEntityException => ApiErrorCodes.BusinessRuleRejected,
            ServiceUnavailableException => ApiErrorCodes.DependencyUnavailable,
            _ => ApiErrorCodes.InternalError,
        };
    }
}
