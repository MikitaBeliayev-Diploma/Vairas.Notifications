namespace Vairas.Notifications.Tests.Integrations;

/// <summary>How the service calls its neighbours: its own token, the token of the user, and what a refusal means.</summary>
[TestFixture, Category("Unit")]
public sealed class DependencyClientTests
{
    private const string Origin = "https://dependency.test/";

    private static IOptions<DependencyOptions> Settings
    {
        get
        {
            return Options.Create(
                new DependencyOptions
                {
                    AuthBaseUrl = Origin,
                    UserManagementBaseUrl = Origin,
                    ClientSecret = "synthetic-secret",
                }
            );
        }
    }

    [Test]
    public async Task OAuth_uses_client_credentials_and_caches_valid_tokens()
    {
        var calls = 0;
        using var client = new HttpClient(
            DependencyTransport.AnsweringAsync(async request =>
            {
                calls++;
                Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/connect/token"));
                Assert.That(
                    await request.Content!.ReadAsStringAsync(),
                    Does.Contain("grant_type=client_credentials").And.Contain("scope=identity.validate")
                );
                return DependencyTransport.Json(
                    new
                    {
                        access_token = "synthetic-token",
                        token_type = "Bearer",
                        expires_in = 60,
                    }
                );
            })
        );
        using var tokens = new WorkloadTokenProvider(
            DependencyTransport.FactoryOf(client),
            Settings,
            TimeProvider.System
        );

        Assert.That(await tokens.GetAsync(default), Is.EqualTo("synthetic-token"));
        Assert.That(await tokens.GetAsync(default), Is.EqualTo("synthetic-token"));
        Assert.That(calls, Is.EqualTo(1));
    }

    [TestCase(HttpStatusCode.Unauthorized)]
    [TestCase(HttpStatusCode.ServiceUnavailable)]
    public void OAuth_denials_are_dependencies_not_authority(HttpStatusCode status)
    {
        using var client = new HttpClient(DependencyTransport.Answering(_ => new HttpResponseMessage(status)));
        using var tokens = new WorkloadTokenProvider(
            DependencyTransport.FactoryOf(client),
            Settings,
            TimeProvider.System
        );

        var error = Assert.ThrowsAsync<ServiceUnavailableException>(async () => await tokens.GetAsync(default));

        Assert.That(error!.Message, Is.EqualTo(ErrorMessages.WorkloadTokenUnavailable));
    }

    [Test]
    public async Task Transport_uses_distinct_workload_and_user_bearers_without_shared_headers()
    {
        var identity = Guid.NewGuid();
        var session = Guid.NewGuid();
        var seen = new List<string>();
        using var client = new HttpClient(
            DependencyTransport.Answering(request =>
            {
                seen.Add(request.Headers.Authorization!.Parameter!);
                return request.RequestUri!.AbsolutePath == "/api/v1/users/me"
                    ? DependencyTransport.Json(new { userId = Guid.NewGuid(), status = "Active" })
                    : DependencyTransport.Json(
                        new
                        {
                            active = true,
                            identityId = identity,
                            sessionId = session,
                            validUntil = DateTimeOffset.UtcNow.AddMinutes(1),
                        }
                    );
            })
        );
        var tokens = DependencyTransport.TokensOf("synthetic-workload");

        await new AuthSessionClient(client, tokens, Settings, TimeProvider.System).ValidateAsync(
            identity,
            session,
            default
        );
        await new SelfProfileClient(client, tokens, Settings).GetUserIdAsync("synthetic-user", default);

        Assert.That(seen, Is.EqualTo(new[] { "synthetic-workload", "synthetic-user" }));
        Assert.That(client.DefaultRequestHeaders.Authorization, Is.Null);
    }

    [TestCase(HttpStatusCode.Forbidden, 403)]
    [TestCase(HttpStatusCode.NotFound, 403)]
    [TestCase(HttpStatusCode.Unauthorized, 401)]
    [TestCase(HttpStatusCode.ServiceUnavailable, 503)]
    public void Dependency_status_mapping_is_explicit(HttpStatusCode status, int expected)
    {
        using var client = new HttpClient(DependencyTransport.Answering(_ => new HttpResponseMessage(status)));
        var profiles = new SelfProfileClient(client, DependencyTransport.TokensOf("synthetic-workload"), Settings);

        var error = Assert.CatchAsync<VairasBaseException>(async () =>
            await profiles.GetUserIdAsync("synthetic-user", default)
        );

        Assert.That(error!.ToStatusCode(), Is.EqualTo(expected));
    }

    [Test]
    public void A_refused_token_of_the_service_itself_is_a_fault_and_not_a_reason_to_sign_in_again()
    {
        using var client = new HttpClient(
            DependencyTransport.Answering(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized))
        );
        var sessions = new AuthSessionClient(
            client,
            DependencyTransport.TokensOf("synthetic-workload"),
            Settings,
            TimeProvider.System
        );

        Assert.ThrowsAsync<ServiceUnavailableException>(async () =>
            await sessions.ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), default)
        );
    }

    [Test]
    public void Incomplete_or_invalid_authority_payload_and_network_failure_fail_closed()
    {
        foreach (var body in new[] { "{}", "not-json", "null" })
        {
            using var client = new HttpClient(
                DependencyTransport.Answering(_ => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(body),
                })
            );
            var sessions = new AuthSessionClient(
                client,
                DependencyTransport.TokensOf("synthetic-workload"),
                Settings,
                TimeProvider.System
            );

            Assert.ThrowsAsync<ServiceUnavailableException>(
                async () => await sessions.ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), default),
                body
            );
        }

        using var failedClient = new HttpClient(
            DependencyTransport.Answering(_ => throw new HttpRequestException("synthetic network failure"))
        );
        var failed = new AuthSessionClient(
            failedClient,
            DependencyTransport.TokensOf("synthetic-workload"),
            Settings,
            TimeProvider.System
        );

        var error = Assert.ThrowsAsync<ServiceUnavailableException>(async () =>
            await failed.ValidateAsync(Guid.NewGuid(), Guid.NewGuid(), default)
        );

        Assert.That(error!.Message, Is.EqualTo(ErrorMessages.DependencyUnavailable));
    }

    [Test]
    public void A_session_that_is_closed_or_is_not_the_one_asked_about_is_told_apart()
    {
        var identity = Guid.NewGuid();
        var session = Guid.NewGuid();
        object answer = new { };
        using var client = new HttpClient(DependencyTransport.Answering(_ => DependencyTransport.Json(answer)));
        var sessions = new AuthSessionClient(
            client,
            DependencyTransport.TokensOf("synthetic-workload"),
            Settings,
            TimeProvider.System
        );

        answer = new
        {
            active = false,
            identityId = identity,
            sessionId = session,
            validUntil = DateTimeOffset.UtcNow.AddMinutes(1),
        };
        var closed = Assert.ThrowsAsync<UnauthorizedException>(async () =>
            await sessions.ValidateAsync(identity, session, default)
        );
        answer = new
        {
            active = true,
            identityId = identity,
            sessionId = session,
            validUntil = DateTimeOffset.UtcNow.AddMinutes(-1),
        };

        Assert.Multiple(() =>
        {
            Assert.That(closed!.Message, Is.EqualTo(ErrorMessages.SessionInvalid));
            Assert.ThrowsAsync<ServiceUnavailableException>(
                async () => await sessions.ValidateAsync(identity, session, default),
                "An answer that is already out of date is a fault of the dependency."
            );
            Assert.ThrowsAsync<ServiceUnavailableException>(async () =>
                await sessions.ValidateAsync(identity, Guid.NewGuid(), default)
            );
        });
    }

    [Test]
    public async Task Correlation_handler_reads_current_request_even_when_reused()
    {
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var seen = new List<string>();
        var inner = DependencyTransport.Answering(request =>
        {
            seen.Add(request.Headers.GetValues("X-Correlation-ID").Single());
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var client = new HttpClient(new DependencyCorrelationHandler(accessor) { InnerHandler = inner });
        foreach (var id in new[] { "first", "second" })
        {
            accessor.HttpContext.Items["CorrelationId"] = id;
            using var response = await client.GetAsync(Origin);
        }

        Assert.That(seen, Is.EqualTo(new[] { "first", "second" }));
    }
}
