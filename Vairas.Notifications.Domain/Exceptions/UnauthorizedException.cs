namespace Vairas.Notifications.Domain.Exceptions;

/// <summary>The caller is not signed in, or the session is no longer active.</summary>
public sealed class UnauthorizedException(
    string message = ErrorMessages.AuthenticationRequired,
    Exception? innerException = null
) : VairasBaseException(message, innerException);
