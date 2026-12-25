namespace Vairas.Notifications.Persistence.EntityTypeConfigurations;

public sealed class NotificationEntityTypeConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable(NotificationMetadata.TableName);
        builder.HasKey(x => new { x.SchoolId, x.NotificationId });
        builder.Property(x => x.Type).HasColumnName(NotificationMetadata.TypeColumn).HasConversion<string>();
        builder.Property(x => x.Status).HasConversion<string>();
        builder.Property(x => x.Revision).IsConcurrencyToken();
    }
}
