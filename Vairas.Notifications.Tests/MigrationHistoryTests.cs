using NUnit.Framework;
using Vairas.Notifications.Persistence;

namespace Vairas.Notifications.Tests;

[TestFixture, Category("Unit")]
public sealed class MigrationHistoryTests
{
    // The history table of an existing database holds exactly these names. A migration whose name changes would be
    // applied to that database a second time.
    [Test]
    public void Migrations_keep_the_names_recorded_in_the_history_of_existing_databases()
    {
        var names = typeof(DatabaseMigrator)
            .Assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith(".sql", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        Assert.That(
            names,
            Is.EqualTo(
                new[]
                {
                    "Vairas.Notifications.Persistance.Migrations.001_InitialNotifications.sql",
                    "Vairas.Notifications.Persistance.Migrations.002_ReceiptsAndIsolation.sql",
                    "Vairas.Notifications.Persistance.Migrations.003_DeliveryWork.sql",
                    "Vairas.Notifications.Persistance.Migrations.004_ContentRetention.sql",
                    "Vairas.Notifications.Persistance.Migrations.005_TemplateAudience.sql",
                }
            )
        );
    }
}
