namespace Vairas.Notifications.Tests.Services;

/// <summary>
/// A real service started from its sources next to the other real services. Its outgoing HTTP calls go to those
/// services in memory, and it reads the signing keys of user tokens from the real Authentication.
/// </summary>
/// <param name="contentRoot">The folder of the API project of the service; its settings files are read from there.</param>
/// <param name="settings">The settings that differ from the files: connection strings and the workload secret.</param>
/// <param name="neighbours">The running Authentication, User Management and School Management.</param>
/// <param name="tokenSchemes">The authentication schemes of the service that validate tokens of Authentication.</param>
/// <param name="provider">The mail provider of the test; only Notifications has one.</param>
public sealed class NeighbourServiceFactory<TProgram>(
    string contentRoot,
    Dictionary<string, string?> settings,
    SchoolEnvironment neighbours,
    string[] tokenSchemes,
    IEmailProvider? provider = null
) : WebApplicationFactory<TProgram>
    where TProgram : class
{
    private const string AuthenticationMetadata = "https://localhost:7100/.well-known/openid-configuration";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing").UseContentRoot(contentRoot);
        // Host settings are there before the host is built; a service may read its connection strings that early.
        foreach (var (key, value) in settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings));
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services =>
        {
            services
                .AddHttpClient("dependencies")
                .ConfigurePrimaryHttpMessageHandler(() => ServiceBridge.To(neighbours));
            foreach (var scheme in tokenSchemes)
            {
                services.PostConfigure<JwtBearerOptions>(scheme, bearer =>
                    bearer.ConfigurationManager = new ConfigurationManager<OpenIdConnectConfiguration>(
                        AuthenticationMetadata,
                        new OpenIdConnectConfigurationRetriever(),
                        new HttpDocumentRetriever(neighbours.Auth) { RequireHttps = true }
                    )
                );
            }

            if (provider is not null)
            {
                services.RemoveAll<IEmailProvider>();
                services.AddSingleton(provider);
            }
        });
    }
}
