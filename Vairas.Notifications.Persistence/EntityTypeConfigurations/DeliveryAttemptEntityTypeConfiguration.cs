namespace Vairas.Notifications.Persistence.EntityTypeConfigurations;

public sealed class DeliveryAttemptEntityTypeConfiguration : IEntityTypeConfiguration<DeliveryAttempt>
{
    public void Configure(EntityTypeBuilder<DeliveryAttempt> builder)
    {
        builder.ToTable(DeliveryAttemptMetadata.TableName);
        builder.HasKey(x => new { x.SchoolId, x.AttemptId });
        builder.Property(x => x.Number).HasColumnName(DeliveryAttemptMetadata.NumberColumn);
        builder.Property(x => x.Status).HasConversion<string>();
    }
}
