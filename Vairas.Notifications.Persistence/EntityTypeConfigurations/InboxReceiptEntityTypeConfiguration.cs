namespace Vairas.Notifications.Persistence.EntityTypeConfigurations;

public sealed class InboxReceiptEntityTypeConfiguration : IEntityTypeConfiguration<InboxReceipt>
{
    public void Configure(EntityTypeBuilder<InboxReceipt> builder)
    {
        builder.ToTable(InboxReceiptMetadata.TableName);
        builder.HasKey(x => new
        {
            x.SchoolId,
            x.Producer,
            x.EventId,
        });
        builder.Property(x => x.Outcome).HasConversion<string>();
    }
}
