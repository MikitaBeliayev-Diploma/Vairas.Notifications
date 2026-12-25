namespace Vairas.Notifications.Security.Actors;

public sealed class NotificationActorFactory(
    AuthSessionClient sessions,
    SelfProfileClient profiles,
    SchoolDirectoryClient schools,
    TimeProvider clock
) : INotificationActorFactory
{
    /// <summary>
    /// Turns the signed token of a request into the acting user of a school. The identity of the token is not the
    /// user, and the token says nothing about schools, so the owners are asked: Authentication about the session,
    /// User Management about the user, School Management about the school and its administrators. The order of the
    /// checks decides which error the caller sees. With <paramref name="administrator"/> anyone who does not
    /// administer the school is refused.
    /// </summary>
    public async Task<NotificationActor> CreateAsync(
        HttpContext http,
        Guid schoolId,
        bool administrator,
        CancellationToken ct
    )
    {
        if (schoolId == Guid.Empty)
        {
            throw new BadRequestException();
        }

        if (
            http.User.Identity?.IsAuthenticated != true
            || !Guid.TryParse(http.User.FindFirstValue(SecurityConstants.SubjectClaim), out var identityId)
            || identityId == Guid.Empty
            || !Guid.TryParse(http.User.FindFirstValue(SecurityConstants.SessionIdClaim), out var sessionId)
            || sessionId == Guid.Empty
        )
        {
            throw new UnauthorizedException(ErrorMessages.InvalidIdentity);
        }

        var started = clock.GetUtcNow();
        var sessionValidUntil = await sessions.ValidateAsync(identityId, sessionId, ct);
        var authorizationHeader = http.Request.Headers.Authorization.ToString();
        if (!authorizationHeader.StartsWith(SecurityConstants.BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedException(ErrorMessages.InvalidIdentity);
        }

        var userToken = authorizationHeader[SecurityConstants.BearerPrefix.Length..];
        var userId = await profiles.GetUserIdAsync(userToken, ct);
        await schools.RequireActiveSchoolAsync(schoolId, userToken, ct);
        var isAdministrator = await schools.IsAdministratorAsync(schoolId, userId, userToken, ct);
        if (administrator && !isAdministrator)
        {
            throw new ForbiddenException();
        }

        // The actor is trusted for a short time from the start of the check, and never longer than the session.
        var trustedUntil = started.AddSeconds(IntegrationConstants.ActorTrustSeconds);
        var validUntil = sessionValidUntil < trustedUntil ? sessionValidUntil : trustedUntil;
        if (validUntil <= clock.GetUtcNow())
        {
            throw new ServiceUnavailableException(ErrorMessages.AuthorityExpired);
        }

        var membership = isAdministrator
            ? SecurityConstants.AdministratorMembership
            : SecurityConstants.RecipientMembership;
        return new(
            schoolId,
            userId,
            isAdministrator,
            validUntil,
            string.Format(
                CultureInfo.InvariantCulture,
                SecurityConstants.AuthorityBasisFormat,
                sessionId,
                schoolId,
                membership
            )
        );
    }
}
