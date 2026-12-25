namespace Vairas.Notifications.Tests.Infrastructure;

/// <summary>
/// The PostgreSQL database of a test run: a Docker container by default, or a database in a disposable cluster
/// given in <c>VAIRAS_TEST_ADMIN_CONNECTION</c>. The tables belong to the administrator of the cluster; the API
/// connects with a restricted runtime role and the workers with a role of their own, as in production.
/// </summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private readonly string password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    private PostgreSqlContainer? container;
    private string database = "";
    private string runtimeRole = "";
    private string workerRole = "";

    /// <summary>The administrator of the cluster, connected to its maintenance database.</summary>
    public string AdminConnection { get; private set; } = "";

    /// <summary>
    /// The owner of the tables. It is a superuser, so row-level security hides nothing from it: the tests use it
    /// to prepare rows and to look at the rows of every school.
    /// </summary>
    public string OwnerConnection { get; private set; } = "";

    public string RuntimeConnection { get; private set; } = "";

    public string WorkerConnection { get; private set; } = "";

    public async Task StartAsync()
    {
        AdminConnection = Environment.GetEnvironmentVariable("VAIRAS_TEST_ADMIN_CONNECTION") ?? "";
        if (AdminConnection.Length == 0)
        {
            container = new PostgreSqlBuilder("postgres:17").Build();
            await container.StartAsync();
            AdminConnection = container.GetConnectionString();
        }

        var suffix = Guid.NewGuid().ToString("N");
        database = "notifications_test_" + suffix;
        runtimeRole = "nt_runtime_" + suffix;
        workerRole = "nt_worker_" + suffix;
        foreach (var role in new[] { runtimeRole, workerRole })
        {
            await ExecuteAsync(
                AdminConnection,
                $"CREATE ROLE {role} LOGIN PASSWORD '{password}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS"
            );
        }

        await ExecuteAsync(AdminConnection, $"CREATE DATABASE {database}");
        OwnerConnection = new NpgsqlConnectionStringBuilder(AdminConnection)
        {
            Database = database,
            Pooling = false,
        }.ConnectionString;
        RuntimeConnection = new NpgsqlConnectionStringBuilder(OwnerConnection)
        {
            Username = runtimeRole,
            Password = password,
        }.ConnectionString;
        WorkerConnection = new NpgsqlConnectionStringBuilder(OwnerConnection)
        {
            Username = workerRole,
            Password = password,
        }.ConnectionString;
        await DatabaseMigrator.MigrateAsync(OwnerConnection);
        // A second run finds nothing to do: the migrations can be applied to an existing database.
        await DatabaseMigrator.MigrateAsync(OwnerConnection);
        var runtimeGrants = await File.ReadAllTextAsync(RepositoryFiles.RuntimeGrants);
        await ExecuteAsync(OwnerConnection, runtimeGrants.Replace("v_notifications_runtime", runtimeRole));
        var workerGrants = await File.ReadAllTextAsync(RepositoryFiles.WorkerGrants);
        await ExecuteAsync(OwnerConnection, workerGrants.Replace("v_notifications_worker", workerRole));
    }

    /// <summary>A context of the owner of the tables. Row-level security does not hide rows from it.</summary>
    public NotificationDbContext OwnerDb()
    {
        return new(new DbContextOptionsBuilder<NotificationDbContext>().UseNpgsql(OwnerConnection).Options);
    }

    /// <summary>Empties every table, so the next test does not see the rows of the previous one.</summary>
    public Task ClearAsync()
    {
        return ExecuteAsync(
            OwnerConnection,
            "TRUNCATE notifications.notification_retention_run,notifications.notification_work,notifications.notification_delivery_attempt,notifications.notification_inbox,notifications.notification_operation,notifications.notification,notifications.notification_template CASCADE"
        );
    }

    public static async Task ExecuteAsync(string connection, string sql)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(sql, db);
        await command.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        if (database.Length > 0)
        {
            await ExecuteAsync(AdminConnection, $"DROP DATABASE IF EXISTS {database} WITH (FORCE)");
        }

        foreach (var role in new[] { runtimeRole, workerRole }.Where(x => x.Length > 0))
        {
            await ExecuteAsync(AdminConnection, $"DROP ROLE IF EXISTS {role}");
        }

        if (container is not null)
        {
            await container.DisposeAsync();
        }
    }
}
