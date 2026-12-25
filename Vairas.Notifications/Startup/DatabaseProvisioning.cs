namespace Vairas.Notifications.Startup;

/// <summary>
/// `--initialize`: creates the three database roles of the service and its database, as a database administrator.
/// Nothing that already exists is changed, so the command may be repeated.
/// </summary>
public static class DatabaseProvisioning
{
    private const string DatabaseName = "vairas_notifications";
    private const string MigrationRole = "v_notifications_migration";
    private const string RuntimeRole = "v_notifications_runtime";
    private const string WorkerRole = "v_notifications_worker";

    /// <summary>A shorter password of a service role is refused.</summary>
    private const int ShortestPassword = 20;

    private static readonly (string Role, string PasswordVariable)[] ServiceRoles =
    [
        (MigrationRole, ConfigurationConstants.MigrationPasswordVariable),
        (RuntimeRole, ConfigurationConstants.RuntimePasswordVariable),
        (WorkerRole, ConfigurationConstants.WorkerPasswordVariable),
    ];

    /// <summary>Returns the connection string of the migration role to the service database.</summary>
    public static async Task<string> ProvisionAsync(CancellationToken ct = default)
    {
        var administratorConnection = Environment.GetEnvironmentVariable(
            ConfigurationConstants.ProvisionConnectionVariable
        ) ?? throw new InvalidOperationException($"Supply {ConfigurationConstants.ProvisionConnectionVariable}.");
        await using var connection = new NpgsqlConnection(administratorConnection);
        await connection.OpenAsync(ct);
        foreach (var (role, passwordVariable) in ServiceRoles)
        {
            await EnsureRoleAsync(connection, role, passwordVariable, ct);
        }

        await ExecuteAsync(connection, $"GRANT {MigrationRole} TO CURRENT_USER", ct);
        await EnsureDatabaseAsync(connection, ct);
        await ExecuteAsync(
            connection,
            $"REVOKE CONNECT,CREATE,TEMPORARY ON DATABASE {DatabaseName} FROM PUBLIC; GRANT CONNECT ON DATABASE {DatabaseName} TO {MigrationRole},{RuntimeRole},{WorkerRole}",
            ct
        );
        return new NpgsqlConnectionStringBuilder(administratorConnection)
        {
            Database = DatabaseName,
            Username = MigrationRole,
            Password = Environment.GetEnvironmentVariable(ConfigurationConstants.MigrationPasswordVariable),
            Pooling = false,
        }.ConnectionString;
    }

    private static async Task EnsureRoleAsync(
        NpgsqlConnection connection,
        string role,
        string passwordVariable,
        CancellationToken ct
    )
    {
        var password = Environment.GetEnvironmentVariable(passwordVariable);
        if (string.IsNullOrWhiteSpace(password) || password.Length < ShortestPassword)
        {
            throw new InvalidOperationException("Supply strong database credentials externally.");
        }

        await using var exists = new NpgsqlCommand(
            "SELECT rolsuper OR rolbypassrls OR rolcreatedb OR rolcreaterole FROM pg_roles WHERE rolname=@role",
            connection
        );
        exists.Parameters.AddWithValue("role", role);
        var unsafeRole = await exists.ExecuteScalarAsync(ct);
        if (unsafeRole is true)
        {
            throw new InvalidOperationException("A service role has unsafe privileges.");
        }

        // Never silently rotate a live service role's password.
        if (unsafeRole is not null)
        {
            return;
        }

        // CREATE ROLE takes no parameters, so the server itself quotes the name and the password.
        await using var quote = new NpgsqlCommand(
            "SELECT format('CREATE ROLE %I LOGIN PASSWORD %L NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS',@role,@password)",
            connection
        );
        quote.Parameters.AddWithValue("role", role);
        quote.Parameters.AddWithValue("password", password);
        await ExecuteAsync(connection, (string)(await quote.ExecuteScalarAsync(ct))!, ct);
    }

    private static async Task EnsureDatabaseAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var database = new NpgsqlCommand(
            "SELECT pg_get_userbyid(datdba) FROM pg_database WHERE datname=@name",
            connection
        );
        database.Parameters.AddWithValue("name", DatabaseName);
        var owner = await database.ExecuteScalarAsync(ct);
        if (owner is string name && name != MigrationRole)
        {
            throw new InvalidOperationException("Existing Notifications database has a different owner.");
        }

        if (owner is null)
        {
            await ExecuteAsync(connection, $"CREATE DATABASE {DatabaseName} OWNER {MigrationRole}", ct);
        }
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}
