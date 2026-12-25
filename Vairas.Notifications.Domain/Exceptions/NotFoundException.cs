namespace Vairas.Notifications.Domain.Exceptions;

/// <summary>The resource does not exist or the caller may not know that it does.</summary>
public sealed class NotFoundException(string message = ErrorMessages.NotFound, Exception? innerException = null)
    : VairasBaseException(message, innerException);
