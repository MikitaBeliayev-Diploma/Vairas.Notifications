namespace Vairas.Notifications.Business.Models;

/// <summary>
/// The user who acts in a school, whether the user administers it, and the moment until which the session and the
/// membership were confirmed.
/// </summary>
public sealed record NotificationActor(
    Guid SchoolId,
    Guid UserId,
    bool Administrator,
    DateTimeOffset ValidUntil,
    string AuthorityBasis
)
{
    /// <summary>
    /// The authority is issued for 30 seconds from the same clock. One second of tolerance keeps a small backward
    /// step of that clock (time synchronisation) from being read as an authority that is valid for too long.
    /// </summary>
    private const int LongestTrustSeconds = 31;

    /// <summary>The actor must be a confirmed user of this school.</summary>
    public void RequireMemberOf(Guid schoolId)
    {
        if (UserId == Guid.Empty || SchoolId != schoolId || string.IsNullOrWhiteSpace(AuthorityBasis))
        {
            throw new ForbiddenException();
        }
    }

    /// <summary>The actor must be a confirmed administrator of this school.</summary>
    public void RequireAdministratorOf(Guid schoolId)
    {
        RequireMemberOf(schoolId);
        if (!Administrator)
        {
            throw new ForbiddenException();
        }
    }

    /// <summary>The confirmation must still hold and must not reach further into the future than it can.</summary>
    public void RequireFresh(DateTimeOffset now)
    {
        if (ValidUntil <= now || ValidUntil > now.AddSeconds(LongestTrustSeconds))
        {
            throw new ServiceUnavailableException(ErrorMessages.AuthorityExpired);
        }
    }
}
