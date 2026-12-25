namespace Vairas.Notifications.Integrations;

public sealed class RecipientScopeClient(
    HttpClient http,
    IWorkloadTokenProvider tokens,
    IOptions<DependencyOptions> options
) : DependencyClient(http, tokens), IRecipientScopeClient
{
    public Task<RecipientScope> GetRecipientsAsync(SourceFact source, CancellationToken ct)
    {
        return PostFactAsync<RecipientScope>(
            options.Value.SchoolBaseUrl,
            IntegrationConstants.RecipientsPath,
            new
            {
                source.SchoolId,
                source.EnrollmentIds,
                source.TeacherId,
                source.Kind,
            },
            ct
        );
    }
}
