namespace Vairas.Notifications.Business.Models;

/// <summary>What the mail provider said about one submission.</summary>
public sealed record ProviderAnswer(SubmissionOutcome Outcome, string? MessageId = null, string? ErrorCode = null);
