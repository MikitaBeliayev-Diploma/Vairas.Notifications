namespace Vairas.Notifications.Configuration;

public static class WorkersConfiguration
{
    public static IServiceCollection AddBackgroundWorkers(this IServiceCollection services)
    {
        services.AddHostedService<DeliveryWorker>();
        services.AddHostedService<InboxWorker>();
        return services;
    }
}
