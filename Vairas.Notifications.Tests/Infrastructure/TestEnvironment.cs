namespace Vairas.Notifications.Tests.Infrastructure;

/// <summary>
/// Everything an integration test talks to: the database, the neighbour services, the mail provider and the
/// service under test itself.
/// </summary>
public sealed class TestEnvironment : IAsyncDisposable
{
    private int submissions;

    public TestDatabase Database { get; } = new();

    public DependencyServer Dependencies { get; } = new();

    public ServerLog ServerLog { get; } = new();

    /// <summary>The mail provider is an external mailbox, not a Vairas service, so it is a mock.</summary>
    public Mock<IEmailProvider> Provider { get; } = new();

    /// <summary>What the mail provider answers to every submission from now on.</summary>
    public ProviderAnswer SubmissionAnswer { get; set; } = null!;

    /// <summary>What the mail provider answers when it is asked what became of a submission.</summary>
    public ProviderAnswer ReconciliationAnswer { get; set; } = null!;

    /// <summary>When set, the mail provider does not answer a submission until the service stops waiting.</summary>
    public bool ProviderNeverAnswers { get; set; }

    /// <summary>How many messages were handed to the mail provider since the test began.</summary>
    public int Submissions
    {
        get { return Volatile.Read(ref submissions); }
    }

    public TestApiFactory Factory { get; private set; } = null!;

    public HttpClient Client { get; private set; } = null!;

    public Guid School { get; private set; }

    /// <summary>The subject of the user token. User Management knows this identity as <see cref="User"/>.</summary>
    public Guid Identity { get; private set; }

    public Guid Session { get; private set; }

    /// <summary>The user profile of the school administrator who sends the requests.</summary>
    public Guid User { get; private set; }

    /// <summary>The delivery settings of the service under test; a test may change them until the next reset.</summary>
    public DeliveryOptions Delivery
    {
        get { return Factory.Services.GetRequiredService<DeliveryOptions>(); }
    }

    public async Task StartAsync()
    {
        await Database.StartAsync();
        await Dependencies.StartAsync();
        Factory = new(Database, Dependencies, ServerLog, Provider.Object);
        Client = Factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri(TestApiFactory.PublicOrigin),
                AllowAutoRedirect = false,
            }
        );
    }

    /// <summary>
    /// Prepares the next test: empty tables, neighbours that agree to everything, a mail provider that accepts
    /// every message, the delivery settings of the configuration and a new school with a new administrator.
    /// </summary>
    public async Task ResetAsync()
    {
        await Database.ClearAsync();
        School = Guid.NewGuid();
        Identity = Guid.NewGuid();
        Session = Guid.NewGuid();
        User = Guid.NewGuid();
        Dependencies.Reset();
        Dependencies.Users[Identity] = User;
        ProviderAcceptsEveryMessage();
        Delivery.ReminderMinutes = 1440;
        Delivery.SendingTimeoutSeconds = 120;
        Delivery.MaxRecipients = 500;
        ServerLog.TakeAll();
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token());
    }

    /// <summary>A token of the administrator, for the audience of this service unless another is given.</summary>
    public string Token(string audience = DependencyServer.UserAudience, bool withSession = true)
    {
        return Dependencies.Token(Identity, withSession ? Session : null, audience);
    }

    public async ValueTask DisposeAsync()
    {
        Client?.Dispose();
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        await Dependencies.DisposeAsync();
        await Database.DisposeAsync();
    }

    private void ProviderAcceptsEveryMessage()
    {
        Volatile.Write(ref submissions, 0);
        SubmissionAnswer = new(SubmissionOutcome.Accepted, "synthetic-gmail-id");
        ReconciliationAnswer = new(SubmissionOutcome.Unknown);
        ProviderNeverAnswers = false;
        Provider.Reset();
        Provider
            .Setup(x =>
                x.SubmitAsync(It.IsAny<Notification>(), It.IsAny<DeliveryAttempt>(), It.IsAny<CancellationToken>())
            )
            .Returns<Notification, DeliveryAttempt, CancellationToken>(
                async (_, _, ct) =>
                {
                    Interlocked.Increment(ref submissions);
                    if (ProviderNeverAnswers)
                    {
                        await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                    }

                    return SubmissionAnswer;
                }
            );
        Provider
            .Setup(x =>
                x.ReconcileAsync(It.IsAny<Notification>(), It.IsAny<DeliveryAttempt>(), It.IsAny<CancellationToken>())
            )
            .Returns(() => Task.FromResult(ReconciliationAnswer));
    }
}
