namespace Vairas.Notifications.Integrations;

internal sealed record GmailMessageMetadataResponse(string[]? LabelIds, GmailPayloadResponse? Payload);
