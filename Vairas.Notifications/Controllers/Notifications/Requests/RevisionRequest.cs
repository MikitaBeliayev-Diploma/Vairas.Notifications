namespace Vairas.Notifications.Controllers.Notifications.Requests;

/// <summary>Expected revision for archive or cancellation.</summary>
public sealed record RevisionRequest(long ExpectedRevision);
