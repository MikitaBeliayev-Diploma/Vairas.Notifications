namespace Vairas.Notifications.Integrations;

/// <summary>Which identity a user signs in with, as User Management knows it.</summary>
internal sealed record NotificationBindingResponse(Guid UserId, Guid IdentityId, bool Active, long Revision);
