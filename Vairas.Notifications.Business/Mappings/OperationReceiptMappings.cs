namespace Vairas.Notifications.Business.Mappings;

public static class OperationReceiptMappings
{
    private const string UnreadableReceipt = "The saved answer of the operation cannot be read.";

    /// <summary>The answer saved when the command ran the first time, marked as a repetition.</summary>
    public static MutationDto<TResource> ToReplayedDto<TResource>(this OperationReceipt receipt)
    {
        var saved = JsonSerializer.Deserialize<TResource>(receipt.ResponseJson, StoredJson.Options)
            ?? throw new InvalidOperationException(UnreadableReceipt);
        return new(receipt.OperationId, saved, Replayed: true);
    }
}
