namespace Vairas.Notifications.Tests.Integrations;

/// <summary>The mail provider over the Gmail API: one submission, an honest outcome and no repetition on a guess.</summary>
[TestFixture, Category("Unit")]
public sealed class GmailProviderTests
{
    private const string TokenHost = "oauth2.googleapis.com";

    private static GmailOptions Settings
    {
        get
        {
            return new()
            {
                Enabled = true,
                Sender = "sender@gmail.com",
                ClientId = "synthetic-client",
                ClientSecret = "synthetic-secret",
                RefreshToken = "synthetic-refresh",
            };
        }
    }

    [Test]
    public async Task Gmail_send_uses_OAuth_and_one_encoded_MIME_submission_with_stable_identity()
    {
        var notification = NewNotification();
        var attempt = NewAttempt(notification);
        var requests = new List<string>();
        using var client = new HttpClient(
            DependencyTransport.AnsweringAsync(async request =>
            {
                requests.Add(request.RequestUri!.AbsolutePath);
                if (request.RequestUri.Host == TokenHost)
                {
                    Assert.That(await request.Content!.ReadAsStringAsync(), Does.Contain("grant_type=refresh_token"));
                    return AccessToken("synthetic-access");
                }

                Assert.That(request.Headers.Authorization!.Parameter, Is.EqualTo("synthetic-access"));
                if (request.RequestUri.AbsolutePath.EndsWith("profile", StringComparison.Ordinal))
                {
                    return DependencyTransport.Json(new { emailAddress = "sender@gmail.com" });
                }

                using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
                var raw = json.RootElement.GetProperty("raw").GetString()!;
                raw = raw.Replace('-', '+').Replace('_', '/');
                raw = raw.PadRight((raw.Length + 3) / 4 * 4, '=');
                using var mime = MimeMessage.Load(new MemoryStream(Convert.FromBase64String(raw)));
                Assert.That(mime.MessageId, Is.EqualTo(GmailEmailProvider.RfcMessageId(attempt.ProviderKey)));
                Assert.That(mime.To.Mailboxes.Single().Address, Is.EqualTo(notification.DestinationAddress));
                Assert.That(mime.Subject, Is.EqualTo("Lesson & details"));
                Assert.That(
                    mime.Headers["X-Vairas-Content-Hash"],
                    Is.EqualTo(GmailEmailProvider.ContentHash(notification))
                );
                return DependencyTransport.Json(new { id = "gmail-accepted-id" });
            })
        );
        using var tokens = Tokens(client, Settings);
        var provider = Provider(client, tokens, Settings);

        var result = await provider.SubmitAsync(notification, attempt, default);

        Assert.That(result, Is.EqualTo(new ProviderAnswer(SubmissionOutcome.Accepted, "gmail-accepted-id")));
        Assert.That(requests.Count(x => x.EndsWith("messages/send", StringComparison.Ordinal)), Is.EqualTo(1));
    }

    [TestCase(HttpStatusCode.BadRequest, SubmissionOutcome.PermanentRejection)]
    [TestCase(HttpStatusCode.Unauthorized, SubmissionOutcome.RetryableRejection)]
    [TestCase(HttpStatusCode.Forbidden, SubmissionOutcome.RetryableRejection)]
    [TestCase(HttpStatusCode.TooManyRequests, SubmissionOutcome.RetryableRejection)]
    [TestCase(HttpStatusCode.InternalServerError, SubmissionOutcome.Unknown)]
    [TestCase(HttpStatusCode.RequestTimeout, SubmissionOutcome.Unknown)]
    public async Task Gmail_submission_classifies_definitive_rejection_separately_from_uncertainty(
        HttpStatusCode status,
        SubmissionOutcome outcome
    )
    {
        var notification = NewNotification();
        using var client = new HttpClient(
            DependencyTransport.Answering(request => Prelude(request) ?? new HttpResponseMessage(status))
        );
        using var tokens = Tokens(client, Settings);
        var provider = Provider(client, tokens, Settings);

        var answer = await provider.SubmitAsync(notification, NewAttempt(notification), default);

        Assert.That(answer.Outcome, Is.EqualTo(outcome));
    }

    [Test]
    public async Task Lost_ack_is_unknown_and_authentication_failure_before_submission_is_retryable()
    {
        var notification = NewNotification();
        using var client = new HttpClient(
            DependencyTransport.Answering(request =>
                Prelude(request) ?? throw new HttpRequestException("synthetic acknowledgement lost")
            )
        );
        using var tokens = Tokens(client, Settings);
        var provider = Provider(client, tokens, Settings);
        Assert.That(
            (await provider.SubmitAsync(notification, NewAttempt(notification), default)).Outcome,
            Is.EqualTo(SubmissionOutcome.Unknown)
        );
        using var unavailable = new HttpClient(
            DependencyTransport.Answering(_ => throw new HttpRequestException("synthetic token unavailable"))
        );
        using var unavailableTokens = Tokens(unavailable, Settings);
        var before = Provider(unavailable, unavailableTokens, Settings);
        Assert.That(
            (await before.SubmitAsync(notification, NewAttempt(notification), default)).Outcome,
            Is.EqualTo(SubmissionOutcome.RetryableRejection)
        );
    }

    [Test]
    public async Task Empty_sent_search_is_not_permission_to_retry_and_positive_metadata_proves_acceptance()
    {
        var notification = NewNotification();
        var attempt = NewAttempt(notification);
        var accepted = false;
        var sendCalls = 0;
        using var client = new HttpClient(
            DependencyTransport.Answering(request =>
            {
                if (request.RequestUri!.AbsolutePath.EndsWith("messages/send", StringComparison.Ordinal))
                {
                    sendCalls++;
                }

                var prelude = Prelude(request);
                if (prelude is not null)
                {
                    return prelude;
                }

                if (request.RequestUri.AbsolutePath.EndsWith("messages", StringComparison.Ordinal))
                {
                    Assert.That(
                        Uri.UnescapeDataString(request.RequestUri.Query),
                        Does.Contain("rfc822msgid:" + GmailEmailProvider.RfcMessageId(attempt.ProviderKey))
                    );
                    return accepted
                        ? DependencyTransport.Json(new { messages = new[] { new { id = "accepted-message" } } })
                        : DependencyTransport.Json(new { });
                }

                return DependencyTransport.Json(
                    new
                    {
                        labelIds = new[] { "SENT" },
                        payload = new
                        {
                            headers = new[]
                            {
                                new
                                {
                                    name = "Message-ID",
                                    value = "<" + GmailEmailProvider.RfcMessageId(attempt.ProviderKey) + ">",
                                },
                                new { name = "To", value = notification.DestinationAddress },
                                new { name = "From", value = Settings.Sender },
                                new
                                {
                                    name = "X-Vairas-Content-Hash",
                                    value = GmailEmailProvider.ContentHash(notification),
                                },
                            },
                        },
                    }
                );
            })
        );
        using var tokens = Tokens(client, Settings);
        var provider = Provider(client, tokens, Settings);
        Assert.That(
            (await provider.ReconcileAsync(notification, attempt, default)).Outcome,
            Is.EqualTo(SubmissionOutcome.Unknown)
        );
        accepted = true;
        Assert.That(
            (await provider.ReconcileAsync(notification, attempt, default)).Outcome,
            Is.EqualTo(SubmissionOutcome.Accepted)
        );
        Assert.That(sendCalls, Is.Zero);
    }

    [Test]
    public async Task Wrong_sender_and_invalid_MIME_are_never_submitted()
    {
        var notification = NewNotification();
        var sends = 0;
        using var client = new HttpClient(
            DependencyTransport.Answering(request =>
            {
                if (request.RequestUri!.AbsolutePath.EndsWith("messages/send", StringComparison.Ordinal))
                {
                    sends++;
                }

                return Prelude(request) ?? DependencyTransport.Json(new { id = "unexpected" });
            })
        );
        var otherSender = Settings;
        otherSender.Sender = "other@gmail.com";
        using var wrongTokens = Tokens(client, otherSender);
        var wrong = Provider(client, wrongTokens, otherSender);
        Assert.That(
            (await wrong.SubmitAsync(notification, NewAttempt(notification), default)).ErrorCode,
            Is.EqualTo("GMAIL_SENDER_MISMATCH")
        );
        using var tokens = Tokens(client, Settings);
        var invalid = Provider(client, tokens, Settings);
        var injected = NewNotification("&#13;Injected");
        Assert.That(
            (await invalid.SubmitAsync(injected, NewAttempt(injected), default)).Outcome,
            Is.EqualTo(SubmissionOutcome.PermanentRejection)
        );
        Assert.That(sends, Is.Zero);
    }

    [Test]
    public async Task Unauthorized_submission_invalidates_the_cached_access_token_before_the_next_attempt()
    {
        var notification = NewNotification();
        var issued = 0;
        var sends = 0;
        using var client = new HttpClient(
            DependencyTransport.Answering(request =>
            {
                if (request.RequestUri!.Host == TokenHost)
                {
                    issued++;
                    return AccessToken("access-" + issued);
                }

                if (request.RequestUri.AbsolutePath.EndsWith("profile", StringComparison.Ordinal))
                {
                    return DependencyTransport.Json(new { emailAddress = "sender@gmail.com" });
                }

                sends++;
                return sends == 1
                    ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    : DependencyTransport.Json(new { id = "accepted-after-refresh" });
            })
        );
        using var tokens = Tokens(client, Settings);
        var provider = Provider(client, tokens, Settings);
        Assert.That(
            (await provider.SubmitAsync(notification, NewAttempt(notification), default)).Outcome,
            Is.EqualTo(SubmissionOutcome.RetryableRejection)
        );
        Assert.That(
            (await provider.SubmitAsync(notification, NewAttempt(notification, 2), default)).Outcome,
            Is.EqualTo(SubmissionOutcome.Accepted)
        );
        Assert.That(issued, Is.EqualTo(2));
    }

    [Test]
    public async Task Development_endpoint_overrides_route_token_profile_and_send_to_the_local_double()
    {
        var notification = NewNotification();
        var hosts = new List<string>();
        var options = Settings;
        options.ApiBaseUrl = "https://localhost:8443/gmail/v1/users/me/";
        options.TokenUrl = "https://localhost:8443/token";
        using var client = new HttpClient(
            DependencyTransport.Answering(request =>
            {
                hosts.Add(request.RequestUri!.GetLeftPart(UriPartial.Path));
                return request.RequestUri.AbsolutePath switch
                {
                    "/token" => AccessToken("local-access"),
                    "/gmail/v1/users/me/profile" => DependencyTransport.Json(new { emailAddress = "sender@gmail.com" }),
                    _ => DependencyTransport.Json(new { id = "local-id" }),
                };
            })
        );
        using var tokens = Tokens(client, options);
        var provider = Provider(client, tokens, options);
        Assert.That(
            await provider.SubmitAsync(notification, NewAttempt(notification), default),
            Is.EqualTo(new ProviderAnswer(SubmissionOutcome.Accepted, "local-id"))
        );
        Assert.That(
            hosts,
            Is.EqualTo(
                new[]
                {
                    "https://localhost:8443/token",
                    "https://localhost:8443/gmail/v1/users/me/profile",
                    "https://localhost:8443/gmail/v1/users/me/messages/send",
                }
            )
        );
    }

    [Test]
    public void Gmail_endpoint_overrides_are_accepted_only_in_Development_and_only_as_HTTPS()
    {
        var local = new[]
        {
            ("Gmail:ApiBaseUrl", "https://localhost:8443/gmail/v1/users/me/"),
            ("Gmail:TokenUrl", "https://localhost:8443/token"),
        };
        Assert.That(ValidateGmail("Production").Succeeded, Is.True);
        Assert.That(ValidateGmail("Development", local).Succeeded, Is.True);
        Assert.That(ValidateGmail("Production", local).Failed, Is.True);
        Assert.That(ValidateGmail("Staging", local).Failed, Is.True);
        Assert.That(ValidateGmail("Development", ("Gmail:TokenUrl", "http://localhost:8443/token")).Failed, Is.True);
        Assert.That(ValidateGmail("Development", ("Gmail:ApiBaseUrl", "https://localhost:8443/gmail")).Failed, Is.True);
    }

    [Test]
    public async Task A_mail_provider_that_is_switched_off_sends_nothing_and_allows_a_later_try()
    {
        var notification = NewNotification();
        var disabled = Settings;
        disabled.Enabled = false;
        var requests = 0;
        using var client = new HttpClient(
            DependencyTransport.Answering(_ =>
            {
                requests++;
                return new HttpResponseMessage(HttpStatusCode.OK);
            })
        );
        using var tokens = Tokens(client, disabled);
        var provider = Provider(client, tokens, disabled);

        var submitted = await provider.SubmitAsync(notification, NewAttempt(notification), default);
        var reconciled = await provider.ReconcileAsync(notification, NewAttempt(notification), default);

        Assert.That(submitted.Outcome, Is.EqualTo(SubmissionOutcome.RetryableRejection));
        Assert.That(reconciled.Outcome, Is.EqualTo(SubmissionOutcome.Unknown));
        Assert.That(requests, Is.Zero);
    }

    private static Notification NewNotification(string subject = "Lesson &amp; details")
    {
        return new()
        {
            SchoolId = Guid.NewGuid(),
            NotificationId = Guid.NewGuid(),
            RecipientUserId = Guid.NewGuid(),
            Type = NotificationType.LessonScheduled,
            Subject = subject,
            Body = "Open https://vairas.test/lesson",
            DestinationAddress = "recipient@example.test",
            ContactRevision = "verified-contact",
            SourceContext = SourceContexts.Scheduling,
            SourceId = Guid.NewGuid(),
            SourceRevision = 1,
            SourceEventId = Guid.NewGuid(),
            DispatchKey = "intent",
            ScheduledAt = DateTimeOffset.UtcNow,
        };
    }

    private static DeliveryAttempt NewAttempt(Notification notification, int number = 1)
    {
        return new()
        {
            SchoolId = notification.SchoolId,
            AttemptId = Guid.NewGuid(),
            NotificationId = notification.NotificationId,
            Number = number,
            ProviderKey = Notification.ProviderKey(notification.SchoolId, notification.NotificationId, number),
            Status = AttemptStatus.Started,
            StartedAt = DateTimeOffset.UtcNow,
        };
    }

    private static GmailTokenProvider Tokens(HttpClient client, GmailOptions options)
    {
        return new(DependencyTransport.FactoryOf(client), Options.Create(options), TimeProvider.System);
    }

    private static GmailEmailProvider Provider(HttpClient client, GmailTokenProvider tokens, GmailOptions options)
    {
        return new(client, tokens, Options.Create(options));
    }

    private static HttpResponseMessage AccessToken(string token)
    {
        return DependencyTransport.Json(
            new
            {
                access_token = token,
                token_type = "Bearer",
                expires_in = 3600,
            }
        );
    }

    /// <summary>The answers before a submission: the access token and the mailbox the service is signed in to.</summary>
    private static HttpResponseMessage? Prelude(HttpRequestMessage request)
    {
        if (request.RequestUri!.Host == TokenHost)
        {
            return AccessToken("synthetic-access");
        }

        return request.RequestUri.AbsolutePath.EndsWith("profile", StringComparison.Ordinal)
            ? DependencyTransport.Json(new { emailAddress = "sender@gmail.com" })
            : null;
    }

    private static ValidateOptionsResult ValidateGmail(
        string environment,
        params (string Key, string Value)[] overrides
    )
    {
        var options = new GmailOptions();
        foreach (var (key, value) in overrides)
        {
            if (key == "Gmail:ApiBaseUrl")
            {
                options.ApiBaseUrl = value;
            }

            if (key == "Gmail:TokenUrl")
            {
                options.TokenUrl = value;
            }
        }

        var host = new Mock<IHostEnvironment>();
        host.SetupGet(x => x.EnvironmentName).Returns(environment);
        return new GmailOptionsValidator(host.Object).Validate(null, options);
    }
}
