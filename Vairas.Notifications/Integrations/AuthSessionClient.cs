namespace Vairas.Notifications.Integrations;

public sealed class AuthSessionClient(
    HttpClient http,
    IWorkloadTokenProvider tokens,
    IOptions<DependencyOptions> options,
    TimeProvider clock
) : DependencyClient(http, tokens)
{
    /// <summary>
    /// Asks Authentication whether the session of a signed token is still open. Returns the moment until which the
    /// answer may be relied on. An answer about another session, or one that is already out of date, is a fault of
    /// the dependency and not of the user.
    /// </summary>
    public async Task<DateTimeOffset> ValidateAsync(Guid identityId, Guid sessionId, CancellationToken ct)
    {
        var session = await PostAsync<SessionValidationResponse>(
            options.Value.AuthBaseUrl,
            IntegrationConstants.SessionValidationPath,
            new { identityId, sessionId },
            ct
        );
        if (
            session.IdentityId != identityId
            || session.SessionId != sessionId
            || session.ValidUntil <= clock.GetUtcNow()
        )
        {
            throw new ServiceUnavailableException();
        }

        if (!session.Active)
        {
            throw new UnauthorizedException(ErrorMessages.SessionInvalid);
        }

        return session.ValidUntil;
    }
}
