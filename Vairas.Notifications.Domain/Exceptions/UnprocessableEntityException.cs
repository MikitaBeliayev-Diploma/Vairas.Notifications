namespace Vairas.Notifications.Domain.Exceptions;

/// <summary>The request is valid but a business rule does not allow it in the current state.</summary>
public sealed class UnprocessableEntityException(
    string message = ErrorMessages.BusinessRuleRejected,
    Exception? innerException = null
) : VairasBaseException(message, innerException);
