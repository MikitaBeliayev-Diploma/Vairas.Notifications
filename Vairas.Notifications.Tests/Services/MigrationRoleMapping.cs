namespace Vairas.Notifications.Tests.Services;

/// <summary>
/// The migrations of a neighbour service name its production roles. A test database has roles with names of its
/// own, so every migration command is rewritten to them before it runs.
/// </summary>
public sealed class MigrationRoleMapping(Dictionary<string, string> roles) : DbCommandInterceptor
{
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        foreach (var pair in roles)
        {
            command.CommandText = command.CommandText.Replace(pair.Key, pair.Value, StringComparison.Ordinal);
        }

        return ValueTask.FromResult(result);
    }
}
