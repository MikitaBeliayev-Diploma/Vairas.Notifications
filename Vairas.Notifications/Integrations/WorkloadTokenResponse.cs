namespace Vairas.Notifications.Integrations;

/// <summary>The token endpoint reply to a client-credentials or refresh-token request.</summary>
internal sealed record WorkloadTokenResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("token_type")] string TokenType,
    [property: JsonPropertyName("expires_in")] int ExpiresIn
);
