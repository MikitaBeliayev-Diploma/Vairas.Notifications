namespace Vairas.Notifications.Configuration;

/// <summary>Binds and validates every strongly typed options section; invalid required settings fail at startup.</summary>
public static class OptionsConfiguration
{
    public static IServiceCollection AddNotificationOptions(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        AddValidated<JwtOptions, JwtOptionsValidator>(
            services,
            configuration.GetSection(ConfigurationConstants.AuthenticationSection)
        );
        AddValidated<DependencyOptions, DependencyOptionsValidator>(
            services,
            configuration.GetSection(ConfigurationConstants.DependenciesSection)
        );
        AddValidated<DeliveryOptions, DeliveryOptionsValidator>(
            services,
            configuration.GetSection(ConfigurationConstants.DeliverySection)
        );
        AddValidated<GmailOptions, GmailOptionsValidator>(
            services,
            configuration.GetSection(ConfigurationConstants.GmailSection)
        );
        AddValidated<NotificationBusOptions, NotificationBusOptionsValidator>(
            services,
            configuration.GetSection(ConfigurationConstants.ServiceBusSection)
        );
        // The business layer takes the plain settings object so it does not depend on the options infrastructure.
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<DeliveryOptions>>().Value);
        return services;
    }

    private static void AddValidated<TOptions, TValidator>(IServiceCollection services, IConfigurationSection section)
        where TOptions : class
        where TValidator : class, IValidateOptions<TOptions>
    {
        services.AddOptions<TOptions>().Bind(section).ValidateOnStart();
        services.AddSingleton<IValidateOptions<TOptions>, TValidator>();
    }
}
