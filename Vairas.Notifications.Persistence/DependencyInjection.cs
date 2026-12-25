namespace Vairas.Notifications.Persistence;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the database context, the repositories and the unit of work. The API and the workers connect with
    /// different database roles: the first connection string is the one of the API, the second the one of the
    /// workers. The second may be empty when no worker runs.
    /// </summary>
    public static IServiceCollection AddPersistence(
        this IServiceCollection services,
        string connectionString,
        string deliveryConnectionString
    )
    {
        services.AddDbContext<NotificationDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<INotificationTemplateRepository, NotificationTemplateRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IInboxReceiptRepository, InboxReceiptRepository>();
        services.AddScoped<IOperationReceiptRepository, OperationReceiptRepository>();
        services.AddScoped<IWorkQueueRepository>(_ => new WorkQueueRepository(deliveryConnectionString));
        services.AddScoped<IUnitOfWork>(provider => new UnitOfWork(
            provider.GetRequiredService<NotificationDbContext>(),
            connectionString,
            deliveryConnectionString
        ));
        return services;
    }
}
