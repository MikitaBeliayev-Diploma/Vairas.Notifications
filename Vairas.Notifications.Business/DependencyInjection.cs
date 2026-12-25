namespace Vairas.Notifications.Business;

public static class DependencyInjection
{
    /// <summary>Registers the business services and the clock.</summary>
    public static IServiceCollection AddBusiness(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<INotificationCommandJournal, NotificationCommandJournal>();
        services.AddScoped<INotificationTemplateService, NotificationTemplateService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<INotificationComposer, NotificationComposer>();
        services.AddScoped<ISourceEventProcessor, SourceEventProcessor>();
        services.AddScoped<IDeliveryProcessor, DeliveryProcessor>();
        return services;
    }
}
