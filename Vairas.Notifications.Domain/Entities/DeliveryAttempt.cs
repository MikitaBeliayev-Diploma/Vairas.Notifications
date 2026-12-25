namespace Vairas.Notifications.Domain.Entities;

/// <summary>One submission of a notification to the mail provider and what became of it.</summary>
public sealed class DeliveryAttempt
{
    public required Guid SchoolId { get; init; }
    public required Guid AttemptId { get; init; }
    public required Guid NotificationId { get; init; }
    public int Number { get; init; }
    public string ProviderKey { get; init; } = "";
    public string? ProviderMessageId { get; set; }
    public AttemptStatus Status { get; set; } = AttemptStatus.Started;
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string? ErrorCode { get; set; }

    /// <summary>The provider has not yet given a definite answer about this submission.</summary>
    public bool IsUnresolved => Status is AttemptStatus.Started or AttemptStatus.Unknown;

    /// <summary>Records the answer of the provider. A definite answer is never replaced.</summary>
    public void Finish(AttemptStatus status, DateTimeOffset now, string? providerMessageId, string? errorCode)
    {
        if (!IsUnresolved)
        {
            throw new ConflictException(ErrorMessages.AttemptAlreadyResolved);
        }

        Status = status;
        FinishedAt = now;
        ProviderMessageId = providerMessageId;
        ErrorCode = errorCode;
    }
}
