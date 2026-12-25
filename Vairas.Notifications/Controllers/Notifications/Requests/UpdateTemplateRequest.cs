namespace Vairas.Notifications.Controllers.Notifications.Requests;

/// <summary>Update content with optimistic concurrency.</summary>
public sealed record UpdateTemplateRequest(string SubjectTemplate, string BodyTemplate, long ExpectedRevision);
