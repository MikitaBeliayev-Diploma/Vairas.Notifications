namespace Vairas.Notifications.Startup;

/// <summary>Operator commands that run instead of the web host (`--initialize`, `--purge-content`, `--migrate`, `--grant-*`).</summary>
public static class StartupCommands
{
    private const string InitializeArgument = "--initialize";
    private const string PurgeContentArgument = "--purge-content";
    private const string ApplyArgument = "--apply";
    private const string MigrateArgument = "--migrate";
    private const string GrantRuntimeArgument = "--grant-runtime";
    private const string GrantWorkerArgument = "--grant-worker";
    private const string RuntimeGrantsScript = "runtime-grants.sql";
    private const string WorkerGrantsScript = "worker-grants.sql";
    private const string ScriptDirectory = "database";

    /// <summary>Runs the requested command and returns true, or returns false when the web host should start.</summary>
    public static async Task<bool> TryRunAsync(string[] args)
    {
        if (Has(args, InitializeArgument))
        {
            await InitializeAsync();
        }
        else if (Has(args, PurgeContentArgument))
        {
            await PurgeContentAsync(Has(args, ApplyArgument));
        }
        else if (Has(args, MigrateArgument))
        {
            await DatabaseMigrator.MigrateAsync(RequireMigrationConnection());
        }
        else if (Has(args, GrantWorkerArgument))
        {
            await GrantAsync(RequireMigrationConnection(), WorkerGrantsScript);
        }
        else if (Has(args, GrantRuntimeArgument))
        {
            await GrantAsync(RequireMigrationConnection(), RuntimeGrantsScript);
        }
        else
        {
            return false;
        }

        return true;
    }

    private static bool Has(string[] args, string name)
    {
        return args.Contains(name, StringComparer.Ordinal);
    }

    private static string RequireMigrationConnection()
    {
        return Environment.GetEnvironmentVariable(ConfigurationConstants.MigrationConnectionVariable)
            ?? throw new InvalidOperationException($"Supply {ConfigurationConstants.MigrationConnectionVariable}.");
    }

    /// <summary>Creates the roles and the database, applies the migrations and grants both service roles their rights.</summary>
    private static async Task InitializeAsync()
    {
        var connectionString = await DatabaseProvisioning.ProvisionAsync();
        await DatabaseMigrator.MigrateAsync(connectionString);
        await GrantAsync(connectionString, RuntimeGrantsScript);
        await GrantAsync(connectionString, WorkerGrantsScript);
    }

    private static async Task GrantAsync(string connectionString, string script)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, ScriptDirectory, script)),
            connection
        );
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Counts the finished notifications whose text is due for removal and, when told to, removes it.</summary>
    private static async Task PurgeContentAsync(bool apply)
    {
        var connectionString = RequireMigrationConnection();
        var supplied = Environment.GetEnvironmentVariable(ConfigurationConstants.RetentionBeforeVariable);
        if (!DateTimeOffset.TryParse(supplied, out var cutoff))
        {
            throw new InvalidOperationException($"Supply {ConfigurationConstants.RetentionBeforeVariable}.");
        }

        var count = await ContentRetention.RunAsync(
            connectionString,
            cutoff,
            Environment.GetEnvironmentVariable(ConfigurationConstants.RetentionReasonVariable) ?? "",
            apply
        );
        Console.WriteLine($"Terminal content rows: {count}; applied: {apply}.");
    }
}
