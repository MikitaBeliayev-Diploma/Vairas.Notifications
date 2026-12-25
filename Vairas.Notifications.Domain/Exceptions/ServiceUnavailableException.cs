namespace Vairas.Notifications.Domain.Exceptions;

/// <summary>Something the service depends on did not answer or answered with data that cannot be trusted.</summary>
public sealed class ServiceUnavailableException(
    string message = ErrorMessages.DependencyUnavailable,
    Exception? innerException = null
) : VairasBaseException(message, innerException);
