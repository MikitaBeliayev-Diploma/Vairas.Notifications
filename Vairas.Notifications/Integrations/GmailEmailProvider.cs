namespace Vairas.Notifications.Integrations;

/// <summary>
/// Sends notifications through the Gmail API. Sending is not idempotent, so a lost answer is never repeated on a
/// guess: the outcome is reported as unknown and later looked up in the mailbox by the message ID the service gave
/// the message.
/// </summary>
public sealed class GmailEmailProvider(HttpClient http, IGmailTokenProvider tokens, IOptions<GmailOptions> options)
    : IEmailProvider
{
    public async Task<ProviderAnswer> SubmitAsync(
        Notification notification,
        DeliveryAttempt attempt,
        CancellationToken ct
    )
    {
        var settings = options.Value;
        string token;
        try
        {
            token = await tokens.GetAsync(ct);
            if (await CheckSenderAsync(token, settings, ct) is { } refusal)
            {
                return refusal;
            }
        }
        catch (Exception e)
            when (e is HttpRequestException or JsonException or VairasBaseException or OperationCanceledException)
        {
            return new(SubmissionOutcome.RetryableRejection, ErrorCode: AttemptErrorCodes.GmailNotSubmitted);
        }

        string raw;
        try
        {
            raw = BuildMime(notification, attempt, settings.Sender);
        }
        catch (VairasBaseException)
        {
            return new(SubmissionOutcome.PermanentRejection, ErrorCode: AttemptErrorCodes.InvalidEmailContent);
        }

        // From here on the message may have left: every failure without a definite answer is "unknown".
        try
        {
            using var response = await SendAsync(
                HttpMethod.Post,
                settings.ApiBaseUrl + IntegrationConstants.GmailSendPath,
                token,
                new { raw },
                ct
            );
            return await ReadSubmissionAsync(response, ct);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException)
        {
            return new(SubmissionOutcome.Unknown, ErrorCode: AttemptErrorCodes.GmailAcknowledgementLost);
        }
    }

    public async Task<ProviderAnswer> ReconcileAsync(
        Notification notification,
        DeliveryAttempt attempt,
        CancellationToken ct
    )
    {
        var settings = options.Value;
        try
        {
            var token = await tokens.GetAsync(ct);
            var messageId = RfcMessageId(attempt.ProviderKey);
            var query = string.Format(
                CultureInfo.InvariantCulture,
                IntegrationConstants.GmailSentMessageQueryFormat,
                messageId
            );
            using var search = await SendAsync(
                HttpMethod.Get,
                settings.ApiBaseUrl
                    + string.Format(
                        CultureInfo.InvariantCulture,
                        IntegrationConstants.GmailSearchPathFormat,
                        Uri.EscapeDataString(query)
                    ),
                token,
                null,
                ct
            );
            if (!search.IsSuccessStatusCode)
            {
                return new(SubmissionOutcome.Unknown, ErrorCode: AttemptErrorCodes.GmailReconciliationUnavailable);
            }

            var matches = await search.Content.ReadFromJsonAsync<GmailMessageListResponse>(ct);
            foreach (var match in matches?.Messages ?? [])
            {
                if (string.IsNullOrWhiteSpace(match.Id))
                {
                    continue;
                }

                if (await IsSubmittedMessageAsync(match.Id, messageId, notification, token, settings, ct))
                {
                    return new(SubmissionOutcome.Accepted, match.Id);
                }
            }

            // Search indexing and missing responses do not prove non-acceptance. Never retry on an empty search.
            return new(SubmissionOutcome.Unknown, ErrorCode: AttemptErrorCodes.GmailReconciliationInconclusive);
        }
        catch (Exception e)
            when (e
                    is HttpRequestException
                        or JsonException
                        or VairasBaseException
                        or OperationCanceledException
                        or InvalidOperationException
            )
        {
            return new(SubmissionOutcome.Unknown, ErrorCode: AttemptErrorCodes.GmailReconciliationUnavailable);
        }
    }

    /// <summary>The message ID under which the attempt is later looked up in the mailbox.</summary>
    public static string RfcMessageId(string providerKey)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(providerKey)))
            + IntegrationConstants.MessageIdDomain;
    }

    /// <summary>A hash of what was to be sent and to whom; a message with another hash is not the submitted one.</summary>
    public static string ContentHash(Notification notification)
    {
        return Convert.ToHexStringLower(
            SHA256.HashData(
                JsonSerializer.SerializeToUtf8Bytes(
                    new
                    {
                        notification.SchoolId,
                        notification.NotificationId,
                        notification.DestinationAddress,
                        notification.Subject,
                        notification.Body,
                    },
                    StoredJson.Options
                )
            )
        );
    }

    /// <summary>The message in the form the Gmail API takes: RFC 5322 text in URL-safe Base64 without padding.</summary>
    public static string BuildMime(Notification notification, DeliveryAttempt attempt, string sender)
    {
        var subject = WebUtility.HtmlDecode(notification.Subject);
        if (
            subject.Any(char.IsControl)
            || !MailboxAddress.TryParse(sender, out var from)
            || !MailboxAddress.TryParse(notification.DestinationAddress, out var recipient)
        )
        {
            throw new BadRequestException(ErrorMessages.EmailContentNotValid);
        }

        var message = new MimeMessage
        {
            Subject = subject,
            MessageId = RfcMessageId(attempt.ProviderKey),
            Date = attempt.StartedAt,
            Body = new TextPart("plain") { Text = WebUtility.HtmlDecode(notification.Body) },
        };
        message.From.Add(from);
        message.To.Add(recipient);
        message.Headers.Add(IntegrationConstants.ContentHashHeader, ContentHash(notification));
        using var stream = new MemoryStream();
        message.WriteTo(stream);
        return Convert.ToBase64String(stream.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>
    /// Before anything is sent the service makes sure it is signed in to the mailbox it is configured to send from.
    /// Returns the refusal, or <c>null</c> when the mailbox is the right one.
    /// </summary>
    private async Task<ProviderAnswer?> CheckSenderAsync(string token, GmailOptions settings, CancellationToken ct)
    {
        using var profile = await SendAsync(
            HttpMethod.Get,
            settings.ApiBaseUrl + IntegrationConstants.GmailProfilePath,
            token,
            null,
            ct
        );
        if (!profile.IsSuccessStatusCode)
        {
            if (profile.StatusCode == HttpStatusCode.Unauthorized)
            {
                tokens.Invalidate();
            }

            return new(SubmissionOutcome.RetryableRejection, ErrorCode: AttemptErrorCodes.GmailProfileUnavailable);
        }

        var mailbox = await profile.Content.ReadFromJsonAsync<GmailProfileResponse>(ct);
        if (
            mailbox is null
            || !string.Equals(mailbox.EmailAddress, settings.Sender, StringComparison.OrdinalIgnoreCase)
        )
        {
            return new(SubmissionOutcome.PermanentRejection, ErrorCode: AttemptErrorCodes.GmailSenderMismatch);
        }

        return null;
    }

    private async Task<ProviderAnswer> ReadSubmissionAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            var message = await response.Content.ReadFromJsonAsync<GmailMessageResponse>(ct);
            return
                !string.IsNullOrWhiteSpace(message?.Id)
                && message.Id.Length <= IntegrationConstants.ProviderMessageIdMaxLength
                ? new(SubmissionOutcome.Accepted, message.Id)
                : new(SubmissionOutcome.Unknown, ErrorCode: AttemptErrorCodes.GmailResponseIncomplete);
        }

        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
        {
            return new(SubmissionOutcome.PermanentRejection, ErrorCode: AttemptErrorCodes.GmailRejected);
        }

        if (
            response.StatusCode
            is HttpStatusCode.Unauthorized
                or HttpStatusCode.Forbidden
                or HttpStatusCode.TooManyRequests
        )
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                tokens.Invalidate();
            }

            return new(SubmissionOutcome.RetryableRejection, ErrorCode: AttemptErrorCodes.GmailRejected);
        }

        return new(SubmissionOutcome.Unknown, ErrorCode: AttemptErrorCodes.GmailOutcomeUnknown);
    }

    /// <summary>
    /// A message found by its ID counts as the submitted one only when it lies in the sent folder, goes from the
    /// configured sender to the recipient of the notification and carries the hash of its text.
    /// </summary>
    private async Task<bool> IsSubmittedMessageAsync(
        string providerMessageId,
        string messageId,
        Notification notification,
        string token,
        GmailOptions settings,
        CancellationToken ct
    )
    {
        using var response = await SendAsync(
            HttpMethod.Get,
            settings.ApiBaseUrl
                + string.Format(
                    CultureInfo.InvariantCulture,
                    IntegrationConstants.GmailMetadataPathFormat,
                    Uri.EscapeDataString(providerMessageId)
                ),
            token,
            null,
            ct
        );
        if (!response.IsSuccessStatusCode)
        {
            return false;
        }

        var message = await response.Content.ReadFromJsonAsync<GmailMessageMetadataResponse>(ct);
        return message?.LabelIds?.Contains(IntegrationConstants.GmailSentLabel, StringComparer.Ordinal) == true
            && FindHeader(message, IntegrationConstants.MessageIdHeader)?.Trim('<', '>') == messageId
            && MailboxAddress.TryParse(FindHeader(message, IntegrationConstants.FromHeader), out var from)
            && from.Address.Equals(settings.Sender, StringComparison.OrdinalIgnoreCase)
            && MailboxAddress.TryParse(FindHeader(message, IntegrationConstants.ToHeader), out var to)
            && to.Address.Equals(notification.DestinationAddress, StringComparison.OrdinalIgnoreCase)
            && FindHeader(message, IntegrationConstants.ContentHashHeader) == ContentHash(notification);
    }

    private static string? FindHeader(GmailMessageMetadataResponse message, string name)
    {
        return message
            .Payload?.Headers?.SingleOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?.Value;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string url,
        string token,
        object? body,
        CancellationToken ct
    )
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue(SecurityConstants.BearerScheme, token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        return await http.SendAsync(request, ct);
    }
}
