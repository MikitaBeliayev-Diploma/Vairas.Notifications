namespace Vairas.Notifications.Tests.Infrastructure;

/// <summary>
/// The service under test with its own registrations. Only the edges are replaced: the database is the test
/// database, outgoing HTTP goes to <see cref="DependencyServer"/> and the mail provider is the one of the test.
/// The workers are registered but switched off; a test runs their steps itself.
/// </summary>
public sealed class TestApiFactory(
    TestDatabase database,
    DependencyServer dependencies,
    ServerLog serverLog,
    IEmailProvider provider
) : WebApplicationFactory<NotificationsProgram>
{
    /// <summary>The address the test client calls the service on; the service allows this host only.</summary>
    public const string PublicOrigin = "https://localhost";

    /// <summary>The address of the application the links in notifications lead to.</summary>
    public const string ApplicationOrigin = "https://vairas.test";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // The connection strings are needed before the host is built, so they are given as host settings.
        builder.UseSetting("ConnectionStrings:Notifications", database.RuntimeConnection);
        builder.UseSetting("ConnectionStrings:Delivery", database.WorkerConnection);
        builder.ConfigureAppConfiguration(
            (_, configuration) =>
                configuration.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["Dependencies:AuthBaseUrl"] = DependencyServer.AuthenticationUrl + "/",
                        ["Dependencies:UserManagementBaseUrl"] = DependencyServer.UserManagementUrl + "/",
                        ["Dependencies:SchoolBaseUrl"] = DependencyServer.SchoolManagementUrl + "/",
                        ["Dependencies:SchedulingBaseUrl"] = DependencyServer.SchedulingUrl + "/",
                        ["Dependencies:LearningBaseUrl"] = DependencyServer.LearningTrackingUrl + "/",
                        ["Dependencies:ClientId"] = DependencyServer.ClientId,
                        ["Dependencies:ClientSecret"] = DependencyServer.ClientSecret,
                        ["Authentication:Authority"] = DependencyServer.AuthenticationUrl,
                        ["Authentication:Issuer"] = DependencyServer.AuthenticationUrl,
                        ["Authentication:UserAudience"] = DependencyServer.UserAudience,
                        ["Delivery:ApplicationOrigin"] = ApplicationOrigin,
                        ["Delivery:Enabled"] = "false",
                        ["ServiceBus:Enabled"] = "false",
                    }
                )
        );
        builder.ConfigureLogging(logging => logging.AddProvider(serverLog));
        builder.ConfigureTestServices(services =>
        {
            // The addresses above stay HTTPS, as the settings require. The requests never reach a network: the
            // dependency server is the transport of the outgoing client and of the token metadata download.
            services.AddHttpClient("dependencies").ConfigurePrimaryHttpMessageHandler(dependencies.CreateHandler);
            services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, bearer =>
                bearer.BackchannelHttpHandler = dependencies.CreateHandler()
            );
            services.RemoveAll<IEmailProvider>();
            services.AddSingleton(provider);
        });
    }
}
