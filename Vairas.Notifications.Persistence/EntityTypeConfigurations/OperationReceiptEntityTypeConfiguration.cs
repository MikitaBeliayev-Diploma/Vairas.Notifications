namespace Vairas.Notifications.Persistence.EntityTypeConfigurations;

public sealed class OperationReceiptEntityTypeConfiguration : IEntityTypeConfiguration<OperationReceipt>
{
    public void Configure(EntityTypeBuilder<OperationReceipt> builder)
    {
        builder.ToTable(OperationReceiptMetadata.TableName);
        builder.HasKey(x => new { x.SchoolId, x.OperationId });
        builder.Property(x => x.Channel).HasConversion<string>();
        builder.Property(x => x.Outcome).HasConversion<string>();
        builder.Property(x => x.ResponseJson).HasColumnType(OperationReceiptMetadata.ResponseJsonColumnType);
    }
}
