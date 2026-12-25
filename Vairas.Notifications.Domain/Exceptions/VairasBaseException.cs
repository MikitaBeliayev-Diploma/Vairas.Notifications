namespace Vairas.Notifications.Domain.Exceptions;

/// <summary>
/// An expected application error with a message that is safe to show to a client. The type says what went wrong;
/// the HTTP status and the machine-readable code are chosen from it by the API layer.
/// </summary>
public abstract class VairasBaseException(string message, Exception? innerException = null)
    : Exception(message, innerException);
