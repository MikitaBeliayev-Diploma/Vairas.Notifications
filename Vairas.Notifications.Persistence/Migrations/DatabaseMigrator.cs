namespace Vairas.Notifications.Persistence.Migrations;

/// <summary>Explicit, transactional, checksummed SQL migrations. Never invoked by normal API startup.</summary>
public static class DatabaseMigrator
{
    private const string ScriptExtension = ".sql";
    private const string MigrationModified = "An applied migration was modified.";

    /// <summary>
    /// Takes the migration lock, so two migrators never run at once, and makes sure the schema and the history
    /// table exist.
    /// </summary>
    private const string PrepareSql =
        "SELECT pg_advisory_xact_lock(739215689); CREATE SCHEMA IF NOT EXISTS notifications; SET LOCAL search_path=notifications,pg_catalog; "
        + "CREATE TABLE IF NOT EXISTS notifications.schema_history(version text PRIMARY KEY, checksum text NOT NULL, applied_at timestamptz NOT NULL DEFAULT now())";

    /// <summary>
    /// Applies the scripts that are not in the history yet, in the order of their names, all in one transaction.
    /// A script that was applied before must not have changed since.
    /// </summary>
    public static async Task MigrateAsync(string connectionString, CancellationToken ct = default)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await ExecuteAsync(connection, transaction, PrepareSql, ct);
        var assembly = typeof(DatabaseMigrator).Assembly;
        var scripts = assembly
            .GetManifestResourceNames()
            .Where(x => x.EndsWith(ScriptExtension, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);
        foreach (var script in scripts)
        {
            var sql = await ReadAsync(assembly, script, ct);
            var checksum = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
            var applied = await FindChecksumAsync(connection, transaction, script, ct);
            if (applied is null)
            {
                await ExecuteAsync(connection, transaction, sql, ct);
                await RecordAsync(connection, transaction, script, checksum, ct);
            }
            else if (applied != checksum)
            {
                throw new InvalidOperationException(MigrationModified);
            }
        }

        await transaction.CommitAsync(ct);
    }

    private static async Task<string> ReadAsync(Assembly assembly, string script, CancellationToken ct)
    {
        await using var stream = assembly.GetManifestResourceStream(script)!;
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(ct);
    }

    private static async Task<string?> FindChecksumAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string script,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT checksum FROM notifications.schema_history WHERE version=@version",
            connection,
            transaction
        );
        command.Parameters.AddWithValue("version", script);
        return await command.ExecuteScalarAsync(ct) as string;
    }

    private static async Task RecordAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string script,
        string checksum,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            "INSERT INTO notifications.schema_history(version,checksum) VALUES(@version,@checksum)",
            connection,
            transaction
        );
        command.Parameters.AddWithValue("version", script);
        command.Parameters.AddWithValue("checksum", checksum);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(ct);
    }
}
