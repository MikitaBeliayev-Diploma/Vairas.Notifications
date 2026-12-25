namespace Vairas.Notifications.Persistence.Migrations;

/// <summary>Explicit, transactional SQL migrations. Never invoked by normal API startup.</summary>
public static class DatabaseMigrator
{
    private const string ScriptExtension = ".sql";

    /// <summary>
    /// Takes the migration lock, so two migrators never run at once, and makes sure the schema and the history
    /// table exist.
    /// </summary>
    private const string PrepareSql =
        "SELECT pg_advisory_xact_lock(739215689); CREATE SCHEMA IF NOT EXISTS notifications; SET LOCAL search_path=notifications,pg_catalog; "
        + "CREATE TABLE IF NOT EXISTS notifications.schema_history(version text PRIMARY KEY, checksum text NOT NULL, applied_at timestamptz NOT NULL DEFAULT now())";

    /// <summary>
    /// Applies the scripts that are not in the history yet, in the order of their names, all in one transaction.
    /// A script is known by its name; the checksum of its text is kept in the history for reference only.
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
            if (await IsAppliedAsync(connection, transaction, script, ct))
            {
                continue;
            }

            var sql = await ReadAsync(assembly, script, ct);
            var checksum = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
            await ExecuteAsync(connection, transaction, sql, ct);
            await RecordAsync(connection, transaction, script, checksum, ct);
        }

        await transaction.CommitAsync(ct);
    }

    private static async Task<string> ReadAsync(Assembly assembly, string script, CancellationToken ct)
    {
        await using var stream = assembly.GetManifestResourceStream(script)!;
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(ct);
    }

    private static async Task<bool> IsAppliedAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string script,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS(SELECT 1 FROM notifications.schema_history WHERE version=@version)",
            connection,
            transaction
        );
        command.Parameters.AddWithValue("version", script);
        return (bool)(await command.ExecuteScalarAsync(ct))!;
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
