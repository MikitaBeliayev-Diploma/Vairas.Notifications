namespace Vairas.Notifications.Tests.Infrastructure;

/// <summary>Files of the repository the tests read or write, found from the folder of the test assembly.</summary>
public static class RepositoryFiles
{
    public static string Root { get; } = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../.."));

    /// <summary>The grants of the role the API connects with, as the deployment applies them.</summary>
    public static string RuntimeGrants { get; } = Path.Combine(Root, "database/runtime-grants.sql");

    /// <summary>The grants of the role the workers connect with.</summary>
    public static string WorkerGrants { get; } = Path.Combine(Root, "database/worker-grants.sql");

    /// <summary>The exported description of the API; the Gateway and the documentation are built from it.</summary>
    public static string OpenApiExport { get; } = Path.Combine(Root, "api/notifications.openapi.json");
}
