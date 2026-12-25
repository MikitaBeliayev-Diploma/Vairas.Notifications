namespace Vairas.Notifications.Configuration;

public static class AuthorizationConfiguration
{
    /// <summary>
    /// A signed token lets a caller in; what the caller may do in a school is decided for every request by the
    /// actor factory, which asks the owners of sessions, profiles and memberships.
    /// </summary>
    public static IServiceCollection AddEntryAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization();
        services.AddScoped<INotificationActorFactory, NotificationActorFactory>();
        return services;
    }
}
