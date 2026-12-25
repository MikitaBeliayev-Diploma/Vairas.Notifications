namespace Vairas.Notifications.Tests.Infrastructure;

/// <summary>
/// An integration test calls the API over HTTP against the shared PostgreSQL database. Every test starts from
/// empty tables, neighbour services that agree to everything and a new school with a new administrator.
/// Background work is run step by step, as the workers run it.
/// </summary>
public abstract class IntegrationTestBase
{
    protected static readonly JsonSerializerOptions Json = StoredJson.Options;

    protected TestEnvironment Env { get; private set; } = null!;

    protected string Templates
    {
        get { return $"/api/v1/schools/{Env.School:D}/notification-templates"; }
    }

    protected string Notifications
    {
        get { return $"/api/v1/schools/{Env.School:D}/notifications"; }
    }

    [OneTimeSetUp]
    public async Task Start()
    {
        Env = await SharedTestEnvironment.GetAsync();
    }

    [SetUp]
    public Task Reset()
    {
        return Env.ResetAsync();
    }

    [TearDown]
    public void ShowServerLog()
    {
        Env.ServerLog.WriteIfTestFailed();
    }

    protected async Task<HttpResponseMessage> Send(
        HttpMethod method,
        string path,
        object? body = null,
        Guid? key = null,
        string? token = null
    )
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is HttpContent content)
        {
            request.Content = content;
        }
        else if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key.Value.ToString("D"));
        }

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await Env.Client.SendAsync(request);
    }

    /// <summary>Sends a request without any token.</summary>
    protected async Task<HttpResponseMessage> SendAnonymous(HttpMethod method, string path)
    {
        using var client = Env.Factory.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri(TestApiFactory.PublicOrigin) }
        );
        using var request = new HttpRequestMessage(method, path);
        return await client.SendAsync(request);
    }

    /// <summary>Sends a command with a new idempotency key unless the test gives one.</summary>
    protected Task<HttpResponseMessage> Command(HttpMethod method, string path, object body, Guid? key = null)
    {
        return Send(method, path, body, key ?? Guid.NewGuid());
    }

    /// <summary>Checks the status of the response and returns its body.</summary>
    protected static async Task<string> ReadText(
        Task<HttpResponseMessage> request,
        HttpStatusCode expected = HttpStatusCode.OK
    )
    {
        using var response = await request;
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(expected), text);
        return text;
    }

    protected static async Task<T> Read<T>(
        Task<HttpResponseMessage> request,
        HttpStatusCode expected = HttpStatusCode.OK
    )
    {
        return JsonSerializer.Deserialize<T>(await ReadText(request, expected), Json)!;
    }

    protected static async Task Expect(HttpStatusCode expected, Task<HttpResponseMessage> request)
    {
        await ReadText(request, expected);
    }

    /// <summary>
    /// Checks that a request was refused with a problem: its status, its code and the correlation ID, which must be
    /// the one of the response header. With <paramref name="title"/> the reason named in the problem is checked too.
    /// </summary>
    protected static async Task Problem(
        Task<HttpResponseMessage> request,
        int status,
        string code,
        string? title = null
    )
    {
        using var response = await request;
        var text = await response.Content.ReadAsStringAsync();
        Assert.That((int)response.StatusCode, Is.EqualTo(status), text);
        Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
        using var json = JsonDocument.Parse(text);
        Assert.That(json.RootElement.GetProperty("code").GetString(), Is.EqualTo(code));
        Assert.That(
            json.RootElement.GetProperty("correlationId").GetString(),
            Is.EqualTo(response.Headers.GetValues("X-Correlation-ID").Single())
        );
        if (title is not null)
        {
            Assert.That(json.RootElement.GetProperty("title").GetString(), Is.EqualTo(title));
        }
    }

    protected Task<HttpResponseMessage> CreateTemplate(CreateTemplateRequest request, Guid? key = null)
    {
        return Command(HttpMethod.Post, Templates, request, key);
    }

    protected Task<HttpResponseMessage> UpdateTemplate(Guid template, UpdateTemplateRequest request)
    {
        return Command(HttpMethod.Put, $"{Templates}/{template:D}", request);
    }

    protected Task<HttpResponseMessage> ArchiveTemplate(Guid template, long revision, Guid? key = null)
    {
        return Command(HttpMethod.Post, $"{Templates}/{template:D}/archive", new RevisionRequest(revision), key);
    }

    protected Task<HttpResponseMessage> Cancel(Guid notification, long revision, Guid? key = null)
    {
        return Command(HttpMethod.Post, $"{Notifications}/{notification:D}/cancel", new RevisionRequest(revision), key);
    }

    /// <summary>
    /// Writes a prepared notification about a lesson straight into the database, as its owner. Without
    /// <paramref name="school"/> it belongs to the school of the test.
    /// </summary>
    protected async Task SeedNotificationAsync(
        Guid id,
        Guid recipient,
        string status = "Pending",
        Guid? template = null,
        Guid? school = null
    )
    {
        await using var connection = new NpgsqlConnection(Env.Database.OwnerConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO notifications.notification(school_id,notification_id,recipient_user_id,notification_type,subject,body,destination_address,contact_revision,
                source_context,source_id,source_revision,source_event_id,dispatch_key,scheduled_at,status,attempt_count,created_at,updated_at,template_id,template_revision)
            VALUES(@school,@id,@user,'LessonScheduled','Immutable subject','Immutable body','synthetic@example.test','contact-1','Scheduling',@id,1,@id,@dispatch,
                now(),@status,CASE WHEN @status='Pending' THEN 0 ELSE 1 END,now(),now(),@template,CASE WHEN @template IS NULL THEN NULL ELSE 1 END)
            """,
            connection
        );
        command.Parameters.AddWithValue("school", school ?? Env.School);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("user", recipient);
        command.Parameters.AddWithValue("dispatch", id.ToString("D"));
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("template", NpgsqlTypes.NpgsqlDbType.Uuid, (object?)template ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>The notifications of the school of the test, read as the owner of the tables.</summary>
    protected async Task<Notification[]> NotificationsAsync()
    {
        await using var db = Env.Database.OwnerDb();
        return await db
            .Notifications.AsNoTracking()
            .Where(x => x.SchoolId == Env.School)
            .OrderBy(x => x.CreatedAt)
            .ToArrayAsync();
    }

    protected async Task<Notification> NotificationAsync(Guid notificationId)
    {
        return (await NotificationsAsync()).Single(x => x.NotificationId == notificationId);
    }

    protected async Task<DeliveryAttempt?> LatestAttemptAsync(Guid notificationId)
    {
        await using var db = Env.Database.OwnerDb();
        return await db
            .DeliveryAttempts.AsNoTracking()
            .Where(x => x.NotificationId == notificationId)
            .OrderByDescending(x => x.Number)
            .FirstOrDefaultAsync();
    }

    /// <summary>The record that a message was handled; null while it was not.</summary>
    protected async Task<InboxReceipt?> InboxReceiptAsync(SourceMessage message)
    {
        await using var db = Env.Database.OwnerDb();
        return await db
            .InboxReceipts.AsNoTracking()
            .SingleOrDefaultAsync(x => x.SchoolId == message.SchoolId && x.EventId == message.EventId);
    }

    /// <summary>Handles one message of a neighbour service, as the inbox worker does after decoding it.</summary>
    protected Task ConsumeAsync(SourceMessage message)
    {
        return RunWorkerStepAsync<ISourceEventProcessor, bool>(async service =>
        {
            await service.ProcessAsync(message, default);
            return true;
        });
    }

    /// <summary>Runs one delivery step for a notification, as the delivery worker does, and returns its new state.</summary>
    protected Task<NotificationStatus?> ProcessAsync(Guid notificationId)
    {
        return RunWorkerStepAsync<IDeliveryProcessor, NotificationStatus?>(service =>
            service.ProcessAsync(new(Env.School, notificationId), default)
        );
    }

    /// <summary>Runs one step of background work in a scope of its own, as the workers do.</summary>
    private async Task<TResult> RunWorkerStepAsync<TService, TResult>(Func<TService, Task<TResult>> step)
        where TService : notnull
    {
        await using var scope = Env.Factory.Services.CreateAsyncScope();
        return await step(scope.ServiceProvider.GetRequiredService<TService>());
    }
}
