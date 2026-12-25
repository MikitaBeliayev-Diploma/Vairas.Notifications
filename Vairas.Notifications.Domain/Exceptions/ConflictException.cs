namespace Vairas.Notifications.Domain.Exceptions;

/// <summary>The request conflicts with the stored state: a stale revision, a reused key or a finished delivery.</summary>
public sealed class ConflictException(string message = ErrorMessages.ResourceConflict, Exception? innerException = null)
    : VairasBaseException(message, innerException);
