namespace Vairas.Notifications.Business.Services;

/// <summary>
/// The JSON form of everything the service stores or hashes: saved command answers, command fingerprints and message
/// payloads. Changing these options changes what was already written to the database.
/// </summary>
public static class StoredJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };
}
