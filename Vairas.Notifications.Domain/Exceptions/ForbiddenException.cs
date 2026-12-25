namespace Vairas.Notifications.Domain.Exceptions;

/// <summary>The caller is known but may not do this.</summary>
public sealed class ForbiddenException(string message = ErrorMessages.AccessDenied, Exception? innerException = null)
    : VairasBaseException(message, innerException);
