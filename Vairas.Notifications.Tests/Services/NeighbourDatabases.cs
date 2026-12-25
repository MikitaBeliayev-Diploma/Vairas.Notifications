namespace Vairas.Notifications.Tests.Services;

/// <summary>
/// The databases of the neighbour services that own the sources, created in the PostgreSQL cluster of the test
/// run: each gets its own database and roles, the migrations of the service and its grant scripts. They are
/// removed when the test ends.
/// </summary>
public sealed class NeighbourDatabases(string adminConnection) : IAsyncDisposable
{
    private readonly string suffix = Guid.NewGuid().ToString("N");
    private readonly List<string> databases = [];
    private readonly List<string> roles = [];

    /// <summary>Creates the database of one service and returns the connections of its owner and of its API.</summary>
    /// <param name="prefix">A short name of the service; the names of the database and of the roles begin with it.</param>
    /// <param name="migrationRole">The production role the migrations run as; here it is the administrator.</param>
    /// <param name="canonicalRoles">The production roles of the service; the API connects with the first of them.</param>
    /// <param name="service">The folder of the repository of the service.</param>
    /// <param name="scripts">The grant scripts in the <c>database</c> folder of the service, in the order they are applied.</param>
    /// <param name="migrate">Applies the migrations of the service with the connection of the owner and the role names.</param>
    public async Task<(string Owner, string Runtime)> CreateAsync(
        string prefix,
        string migrationRole,
        string[] canonicalRoles,
        string service,
        string[] scripts,
        Func<string, Dictionary<string, string>, Task> migrate
    )
    {
        var database = "nt_" + prefix + "_" + suffix;
        await TestDatabase.ExecuteAsync(adminConnection, $"CREATE DATABASE {database}");
        databases.Add(database);
        var owner = new NpgsqlConnectionStringBuilder(adminConnection)
        {
            Database = database,
            Pooling = false,
        }.ConnectionString;
        var map = new Dictionary<string, string>
        {
            [migrationRole] = new NpgsqlConnectionStringBuilder(owner).Username!,
        };
        foreach (var canonical in canonicalRoles)
        {
            var role = prefix + "_" + canonical.Split('_').Last() + "_" + suffix;
            map[canonical] = role;
            roles.Add(role);
            await TestDatabase.ExecuteAsync(
                adminConnection,
                $"CREATE ROLE {role} LOGIN PASSWORD '{suffix}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS"
            );
        }

        await migrate(owner, map);
        foreach (var file in scripts)
        {
            // Lines that begin with a backslash are commands of the psql client, not SQL.
            var lines = await File.ReadAllLinesAsync(
                Path.Combine(RepositoryFiles.Root, "..", service, "database", file)
            );
            var sql = string.Join('\n', lines.Where(x => !x.TrimStart().StartsWith('\\')));
            foreach (var pair in map)
            {
                sql = sql.Replace(pair.Key, pair.Value, StringComparison.Ordinal);
            }

            await TestDatabase.ExecuteAsync(owner, sql);
        }

        var runtime = new NpgsqlConnectionStringBuilder(owner)
        {
            Username = map[canonicalRoles[0]],
            Password = suffix,
        }.ConnectionString;
        return (owner, runtime);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var database in databases)
        {
            await TestDatabase.ExecuteAsync(adminConnection, $"DROP DATABASE IF EXISTS {database} WITH (FORCE)");
        }

        foreach (var role in roles)
        {
            await TestDatabase.ExecuteAsync(adminConnection, $"DROP ROLE IF EXISTS {role}");
        }
    }
}
