namespace Vairas.Notifications.Constants;

/// <summary>Names of configuration sections, keys and environment variables read by the host.</summary>
public static class ConfigurationConstants
{
    public const string ConnectionStringName = "Notifications";

    /// <summary>The connection of the database role the workers use.</summary>
    public const string DeliveryConnectionStringName = "Delivery";

    public const string AuthenticationSection = "Authentication";
    public const string DependenciesSection = "Dependencies";
    public const string DeliverySection = "Delivery";
    public const string GmailSection = "Gmail";
    public const string ServiceBusSection = "ServiceBus";

    public const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>The connection of the migration role; read by <c>--migrate</c>, <c>--grant-*</c> and <c>--purge-content</c>.</summary>
    public const string MigrationConnectionVariable = "VAIRAS_MIGRATION_CONNECTION";

    /// <summary>The connection of a database administrator; read only by <c>--initialize</c>.</summary>
    public const string ProvisionConnectionVariable = "VAIRAS_PROVISION_CONNECTION";

    public const string MigrationPasswordVariable = "VAIRAS_MIGRATION_PASSWORD";
    public const string RuntimePasswordVariable = "VAIRAS_RUNTIME_PASSWORD";
    public const string WorkerPasswordVariable = "VAIRAS_WORKER_PASSWORD";

    /// <summary>The text of notifications finished before this moment is removed by <c>--purge-content</c>.</summary>
    public const string RetentionBeforeVariable = "VAIRAS_RETENTION_BEFORE";

    public const string RetentionReasonVariable = "VAIRAS_RETENTION_REASON";
}
