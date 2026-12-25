namespace Vairas.Notifications.Constants;

/// <summary>Authentication scheme names and the token claims the service reads.</summary>
public static class SecurityConstants
{
    public const string BearerScheme = "Bearer";
    public const string BearerPrefix = "Bearer ";

    public const string SubjectClaim = "sub";
    public const string SessionIdClaim = "sid";

    /// <summary>What the authority of an administrator and of an ordinary member is recorded as.</summary>
    public const string AdministratorMembership = "administrator";
    public const string RecipientMembership = "recipient";
    public const string AuthorityBasisFormat = "session:{0:D};school:{1:D};membership:{2}";
}
