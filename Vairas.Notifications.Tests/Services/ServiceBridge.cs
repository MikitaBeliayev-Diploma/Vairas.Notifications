namespace Vairas.Notifications.Tests.Services;

/// <summary>
/// The outgoing HTTP transport of a real service in a test with several real services: a request to the address of
/// a neighbour is passed to that neighbour in memory. The services keep the local addresses of their settings.
/// </summary>
public static class ServiceBridge
{
    public static HttpMessageHandler To(SchoolEnvironment neighbours)
    {
        return DependencyTransport.AnsweringAsync(async request =>
        {
            var client = request.RequestUri!.Port switch
            {
                7100 => neighbours.Auth,
                7001 => neighbours.Users,
                7200 => neighbours.Client,
                7300 => neighbours.Scheduling,
                7500 => neighbours.Learning,
                _ => throw new HttpRequestException("Unexpected origin."),
            };
            using var forward = new HttpRequestMessage(request.Method, request.RequestUri);
            foreach (var header in request.Headers)
            {
                forward.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            if (request.Content is not null)
            {
                forward.Content = new ByteArrayContent(await request.Content.ReadAsByteArrayAsync());
                foreach (var header in request.Content.Headers)
                {
                    forward.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            return await client!.SendAsync(forward);
        });
    }
}
