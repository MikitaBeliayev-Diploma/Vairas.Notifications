namespace Vairas.Notifications;

public static class DependencyInjection
{
    /// <summary>
    /// Registers everything that belongs to the HTTP host: options, serialization, error handling, the OpenAPI
    /// document, outgoing HTTP clients, the background workers, authentication and authorization, health checks and
    /// telemetry. Each concern keeps its own *Configuration class in <c>Configuration/</c>.
    /// </summary>
    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration)
    {
        return services
            .AddNotificationOptions(configuration)
            .AddStrictJsonSerialization()
            .AddExceptionHandling()
            .AddOpenApiDocument()
            .AddDependencyHttpClients()
            .AddBackgroundWorkers()
            .AddBearerAuthentication()
            .AddEntryAuthorization()
            .AddServiceHealthChecks()
            .AddServiceTelemetry(configuration);
    }
}
