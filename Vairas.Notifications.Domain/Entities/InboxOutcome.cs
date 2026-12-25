namespace Vairas.Notifications.Domain.Entities;

/// <summary>What the service did with a message of another service.</summary>
public enum InboxOutcome
{
    Applied,
    Ignored,
    Rejected,
}
