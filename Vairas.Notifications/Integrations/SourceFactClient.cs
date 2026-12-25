namespace Vairas.Notifications.Integrations;

public sealed class SourceFactClient(
    HttpClient http,
    IWorkloadTokenProvider tokens,
    IOptions<DependencyOptions> options
) : DependencyClient(http, tokens), ISourceFactClient
{
    public Task<SourceFact?> FindSourceAsync(string producer, Guid schoolId, Guid sourceId, CancellationToken ct)
    {
        var (baseUrl, format) = producer switch
        {
            SourceProducers.Scheduling => (options.Value.SchedulingBaseUrl, IntegrationConstants.LessonFactPathFormat),
            SourceProducers.Learning => (options.Value.LearningBaseUrl, IntegrationConstants.AssessmentFactPathFormat),
            _ => throw new BadRequestException(ErrorMessages.EventProducerNotValid),
        };
        return FindFactAsync<SourceFact>(baseUrl, Route(format, sourceId, schoolId), ct);
    }
}
