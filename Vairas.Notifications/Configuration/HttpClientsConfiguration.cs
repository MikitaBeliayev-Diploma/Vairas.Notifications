namespace Vairas.Notifications.Configuration;

public static class HttpClientsConfiguration
{
    /// <summary>
    /// Registers the typed clients of the services this one calls. They share one named client, so the timeout and
    /// the correlation header are configured once for every outgoing call, including token acquisition. The mail
    /// provider has a client of its own.
    /// </summary>
    public static IServiceCollection AddDependencyHttpClients(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddTransient<DependencyCorrelationHandler>();
        services.AddSingleton<IWorkloadTokenProvider, WorkloadTokenProvider>();
        services
            .AddHttpClient(IntegrationConstants.DependenciesClientName, http =>
                http.Timeout = IntegrationConstants.DependencyTimeout
            )
            .AddHttpMessageHandler<DependencyCorrelationHandler>()
            .AddTypedClient<AuthSessionClient>()
            .AddTypedClient<SelfProfileClient>()
            .AddTypedClient<SchoolDirectoryClient>()
            .AddTypedClient<ISourceFactClient, SourceFactClient>()
            .AddTypedClient<IRecipientScopeClient, RecipientScopeClient>()
            .AddTypedClient<IContactEvidenceClient, ContactEvidenceClient>();
        services.AddSingleton<IGmailTokenProvider, GmailTokenProvider>();
        // No retry handler may be attached to this client: sending a message is not idempotent.
        services
            .AddHttpClient(IntegrationConstants.GmailClientName, http =>
                http.Timeout = IntegrationConstants.GmailTimeout
            )
            .AddTypedClient<IEmailProvider, GmailEmailProvider>();
        return services;
    }
}
