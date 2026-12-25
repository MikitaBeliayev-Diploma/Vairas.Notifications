namespace Vairas.Notifications.Configuration;

public static class TelemetryConfiguration
{
    public static IServiceCollection AddServiceTelemetry(this IServiceCollection services, IConfiguration configuration)
    {
        // Service Bus publish and process spans join the trace of the operation that caused the message.
        AppContext.SetSwitch(TelemetryConstants.ServiceBusActivitySwitch, true);
        var telemetry = services
            .AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(TelemetryConstants.ServiceName))
            .WithTracing(tracing =>
                tracing
                    .AddSource(TelemetryConstants.ServiceName)
                    .AddSource(TelemetryConstants.ServiceBusSource)
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
            )
            .WithMetrics(metrics =>
                metrics
                    .AddMeter(TelemetryConstants.ServiceName)
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
            );
        if (!string.IsNullOrWhiteSpace(configuration[ConfigurationConstants.OtlpEndpointKey]))
        {
            telemetry.UseOtlpExporter();
        }

        return services;
    }
}
