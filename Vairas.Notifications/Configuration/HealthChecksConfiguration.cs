namespace Vairas.Notifications.Configuration;

public static class HealthChecksConfiguration
{
    private const string DatabaseCheckName = "database";
    private const string WorkerCheckName = "worker";
    private const string ReadyTag = "ready";

    public static IServiceCollection AddServiceHealthChecks(this IServiceCollection services)
    {
        services
            .AddHealthChecks()
            .AddDbContextCheck<NotificationDbContext>(
                DatabaseCheckName,
                tags: [ReadyTag],
                customTestQuery: CanReadRequestTablesAsync
            )
            .AddCheck<WorkQueueHealthCheck>(WorkerCheckName, tags: [ReadyTag]);
        return services;
    }

    /// <summary>
    /// Ready means the migrations are applied and the service may read the tables its requests use, not only that
    /// a connection opens. The results are not used: a missing table or a lost grant makes a query throw. No school
    /// is selected here, so row-level security shows these queries no rows. The tables of the workers are checked
    /// by <see cref="WorkQueueHealthCheck"/>: the role of the requests may not read them.
    /// </summary>
    private static async Task<bool> CanReadRequestTablesAsync(NotificationDbContext db, CancellationToken ct)
    {
        await db.NotificationTemplates.AnyAsync(ct);
        await db.Notifications.AnyAsync(ct);
        await db.OperationReceipts.AnyAsync(ct);
        return true;
    }

    public static WebApplication MapServiceHealthChecks(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks(
            "/health/ready",
            new HealthCheckOptions { Predicate = check => check.Tags.Contains(ReadyTag) }
        );
        return app;
    }
}
