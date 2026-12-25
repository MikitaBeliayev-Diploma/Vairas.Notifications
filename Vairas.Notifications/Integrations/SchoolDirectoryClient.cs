namespace Vairas.Notifications.Integrations;

/// <summary>Asks School Management, as the user, about a school and the people who run it.</summary>
public sealed class SchoolDirectoryClient(
    HttpClient http,
    IWorkloadTokenProvider tokens,
    IOptions<DependencyOptions> options,
    TimeProvider clock
) : DependencyClient(http, tokens)
{
    /// <summary>Passes when the user may see the school and the school is active.</summary>
    public async Task RequireActiveSchoolAsync(Guid schoolId, string userToken, CancellationToken ct)
    {
        var school = await GetAsync<SchoolResponse>(
            options.Value.SchoolBaseUrl,
            Route(IntegrationConstants.SchoolPathFormat, schoolId),
            ct,
            userToken
        );
        if (school.SchoolId != schoolId)
        {
            throw new ServiceUnavailableException();
        }

        if (school.Status != IntegrationConstants.ActiveSchoolStatus)
        {
            throw new ForbiddenException(ErrorMessages.SchoolInactive);
        }
    }

    /// <summary>
    /// Whether the user administers the school right now. Only an administrator may read the list of memberships,
    /// so a user who is refused the list is simply not one.
    /// </summary>
    public async Task<bool> IsAdministratorAsync(Guid schoolId, Guid userId, string userToken, CancellationToken ct)
    {
        var memberships = await FindVisibleAsync<MembershipResponse[]>(
            options.Value.SchoolBaseUrl,
            Route(IntegrationConstants.MembershipsPathFormat, schoolId),
            userToken,
            ct
        );
        if (memberships is null)
        {
            return false;
        }

        var now = clock.GetUtcNow();
        return memberships.Any(x =>
            x.UserId == userId
            && x.Role == IntegrationConstants.AdministratorRole
            && x.StartedAt <= now
            && (x.EndedAt is null || x.EndedAt > now)
        );
    }
}
