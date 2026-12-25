namespace Vairas.Notifications.Persistence.EntityTypeConfigurations;

public sealed class NotificationTemplateEntityTypeConfiguration : IEntityTypeConfiguration<NotificationTemplate>
{
    public void Configure(EntityTypeBuilder<NotificationTemplate> builder)
    {
        builder.ToTable(NotificationTemplateMetadata.TableName);
        builder.HasKey(x => new { x.SchoolId, x.TemplateId });
        builder.Property(x => x.Type).HasColumnName(NotificationTemplateMetadata.TypeColumn).HasConversion<string>();
        builder.Property(x => x.Status).HasConversion<string>();
        builder.Property(x => x.Revision).IsConcurrencyToken();
    }
}
