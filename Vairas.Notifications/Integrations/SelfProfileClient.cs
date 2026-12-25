namespace Vairas.Notifications.Integrations;

/// <summary>
/// Resolves the user a signed-in identity belongs to. The identity of a token is not the user: the user is known
/// only to User Management.
/// </summary>
public sealed class SelfProfileClient(
    HttpClient http,
    IWorkloadTokenProvider tokens,
    IOptions<DependencyOptions> options
) : DependencyClient(http, tokens)
{
    /// <summary>
    /// The ID of the active user who owns the token. The token itself is passed on, because User Management returns
    /// the profile of whoever calls it.
    /// </summary>
    public async Task<Guid> GetUserIdAsync(string userToken, CancellationToken ct)
    {
        var profile = await GetAsync<SelfProfileResponse>(
            options.Value.UserManagementBaseUrl,
            IntegrationConstants.SelfProfilePath,
            ct,
            userToken
        );
        if (profile.UserId == Guid.Empty || profile.Status != IntegrationConstants.ActiveUserStatus)
        {
            throw new ForbiddenException(ErrorMessages.UserInactive);
        }

        return profile.UserId;
    }
}
