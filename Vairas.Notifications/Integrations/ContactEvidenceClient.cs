namespace Vairas.Notifications.Integrations;

/// <summary>
/// Finds the address a user may be written to. Two owners are asked: User Management knows which identity the user
/// signs in with, Authentication knows the confirmed address of that identity.
/// </summary>
public sealed class ContactEvidenceClient(
    HttpClient http,
    IWorkloadTokenProvider tokens,
    IOptions<DependencyOptions> options,
    TimeProvider clock
) : DependencyClient(http, tokens), IContactEvidenceClient
{
    public async Task<ContactEvidence> GetContactAsync(Guid userId, CancellationToken ct)
    {
        var started = clock.GetUtcNow();
        var trustedUntil = started.AddSeconds(IntegrationConstants.ContactTrustSeconds);
        var binding = await FindFactAsync<NotificationBindingResponse>(
            options.Value.UserManagementBaseUrl,
            Route(IntegrationConstants.NotificationBindingPathFormat, userId),
            ct
        );
        if (binding is null)
        {
            return new(userId, false, null, IntegrationConstants.RemovedContactRevision, trustedUntil);
        }

        if (binding.UserId != userId || binding.IdentityId == Guid.Empty || binding.Revision < 1)
        {
            throw new ServiceUnavailableException();
        }

        // The address of an inactive user is never asked for.
        if (!binding.Active)
        {
            return new(userId, false, null, IntegrationConstants.InactiveContactRevision, trustedUntil);
        }

        var email = await GetFactAsync<VerifiedEmailResponse>(
            options.Value.AuthBaseUrl,
            Route(IntegrationConstants.VerifiedEmailPathFormat, binding.IdentityId),
            ct
        );
        var now = clock.GetUtcNow();
        if (
            email.IdentityId != binding.IdentityId
            || email.ValidUntil <= now
            || email.ValidUntil > now.AddSeconds(IntegrationConstants.LongestContactValiditySeconds)
            || email.Revision.Length != IntegrationConstants.EmailRevisionLength
        )
        {
            throw new ServiceUnavailableException();
        }

        // The revision of a contact changes only when the identity or its address changes; a change of the profile
        // that keeps both must not make prepared notifications look out of date.
        var revision = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes($"{binding.IdentityId:D}|{email.Revision}"))
        );
        return new(
            userId,
            email.Eligible,
            email.Email,
            revision,
            email.ValidUntil < trustedUntil ? email.ValidUntil : trustedUntil
        );
    }
}
