namespace Vairas.Notifications.Tests.Api;

/// <summary>What the service answers outside its business rules: malformed requests, health, the API description, startup.</summary>
[TestFixture, Category("Integration"), NonParallelizable]
public sealed class ServiceEndpointTests : IntegrationTestBase
{
    private static CreateTemplateRequest Create
    {
        get
        {
            return new(
                NotificationType.LessonScheduled,
                "Lesson at {{startsAt}}",
                "Open {{appLink}} for {{schoolName}}"
            );
        }
    }

    [Test]
    public async Task Invalid_json_unknown_members_enum_numbers_missing_key_and_empty_values_are_400()
    {
        await Problem(Send(HttpMethod.Post, Templates, Create), 400, "VALIDATION_FAILED");
        foreach (
            var json in new[]
            {
                "{\"type\":1,\"subjectTemplate\":\"a\",\"bodyTemplate\":\"b\"}",
                "{\"type\":\"LessonScheduled\",\"subjectTemplate\":\"a\",\"bodyTemplate\":\"b\",\"channel\":\"Email\"}",
                "{\"type\":\"LessonScheduled\",\"subjectTemplate\":\"a\",\"subjectTemplate\":\"b\",\"bodyTemplate\":\"b\"}",
                "{\"type\":\"LessonScheduled\"}",
                "null",
            }
        )
        {
            using var response = await Send(
                HttpMethod.Post,
                Templates,
                new StringContent(json, Encoding.UTF8, "application/json"),
                Guid.NewGuid()
            );
            Assert.That((int)response.StatusCode, Is.EqualTo(400), json);
        }

        await Problem(
            CreateTemplate(Create with { SubjectTemplate = "{{unknown}}" }),
            400,
            "VALIDATION_FAILED",
            ErrorMessages.PlaceholderUnknown
        );
    }

    [Test]
    public async Task Readiness_checks_real_runtime_permissions_and_OpenAPI_documents_real_surface()
    {
        await Expect(HttpStatusCode.OK, Send(HttpMethod.Get, "/health/ready"));
        await Expect(HttpStatusCode.OK, Send(HttpMethod.Get, "/health/live"));
        string json;
        using (var request = new HttpRequestMessage(HttpMethod.Get, "/openapi/v1.json"))
        {
            request.Headers.Add("X-Correlation-ID", "notification-test-01");
            using var document = await Env.Client.SendAsync(request);
            Assert.That(document.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(document.Headers.GetValues("X-Correlation-ID").Single(), Is.EqualTo("notification-test-01"));
            json = await document.Content.ReadAsStringAsync();
        }

        // The export in the repository is this document: the Gateway and the documentation are built from it.
        Directory.CreateDirectory(Path.GetDirectoryName(RepositoryFiles.OpenApiExport)!);
        await File.WriteAllTextAsync(RepositoryFiles.OpenApiExport, json);
        using var parsed = JsonDocument.Parse(json);
        Assert.That(parsed.RootElement.GetProperty("paths").EnumerateObject().Count(), Is.EqualTo(6));
        var schemas = parsed.RootElement.GetProperty("components").GetProperty("schemas");
        foreach (
            var (schemaName, propertyName) in new[]
            {
                ("CreateTemplateRequest", "type"),
                ("NotificationStatusResponse", "status"),
                ("TemplateResponse", "status"),
            }
        )
        {
            var property = schemas.GetProperty(schemaName).GetProperty("properties").GetProperty(propertyName);
            if (property.TryGetProperty("$ref", out var reference))
            {
                property = schemas.GetProperty(reference.GetString()!.Split('/').Last());
            }

            var values = property.GetProperty("enum");
            Assert.That(values.GetArrayLength(), Is.GreaterThan(1), $"{schemaName}.{propertyName}");
            Assert.That(values.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String), Is.True);
        }

        Assert.That(json, Does.Contain("bearerAuth").And.Contain("DeliveryUnknown").And.Contain("Idempotency-Key"));
    }

    // Readiness also means that a lost grant is noticed: the check reads the tables the requests use.
    [Test]
    public async Task Readiness_fails_when_the_runtime_role_may_not_read_its_tables()
    {
        var role = new NpgsqlConnectionStringBuilder(Env.Database.RuntimeConnection).Username;
        await TestDatabase.ExecuteAsync(
            Env.Database.OwnerConnection,
            $"REVOKE SELECT ON notifications.notification_operation FROM {role}"
        );
        try
        {
            await Expect(HttpStatusCode.ServiceUnavailable, Send(HttpMethod.Get, "/health/ready"));
            await Expect(HttpStatusCode.OK, Send(HttpMethod.Get, "/health/live"));
        }
        finally
        {
            await TestDatabase.ExecuteAsync(
                Env.Database.OwnerConnection,
                $"GRANT SELECT ON notifications.notification_operation TO {role}"
            );
        }

        await Expect(HttpStatusCode.OK, Send(HttpMethod.Get, "/health/ready"));
    }

    // Development hosts validate the container when it is built: every registered service must be constructible
    // and no singleton may hold a scoped service. The test host does not do this by default.
    [Test]
    public async Task The_service_container_passes_build_and_scope_validation()
    {
        await using var factory = Env.Factory.WithWebHostBuilder(builder =>
            builder.UseDefaultServiceProvider(options =>
            {
                options.ValidateOnBuild = true;
                options.ValidateScopes = true;
            })
        );
        using var client = factory.CreateClient(new() { BaseAddress = new Uri(TestApiFactory.PublicOrigin) });

        using var response = await client.GetAsync("/health/ready");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    // The service refuses to start without a connection string instead of failing at the first query.
    [TestCase("")]
    [TestCase("   ")]
    public void A_blank_connection_string_stops_the_service_at_startup(string connection)
    {
        using var factory = Env.Factory.WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:" + ConfigurationConstants.ConnectionStringName, connection)
        );

        var error = Assert.Catch(() => factory.CreateClient());

        Assert.That(error!.ToString(), Does.Contain("is not configured"));
    }

    // The workers connect with a role of their own, so a service that runs one needs the second connection string.
    [TestCase("Delivery:Enabled", "")]
    [TestCase("Delivery:Enabled", "   ")]
    [TestCase("ServiceBus:Enabled", "")]
    public void A_blank_delivery_connection_string_stops_a_service_that_runs_a_worker(string worker, string connection)
    {
        using var factory = Env.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(worker, "true");
            builder.UseSetting("ConnectionStrings:" + ConfigurationConstants.DeliveryConnectionStringName, connection);
        });

        var error = Assert.Catch(() => factory.CreateClient());

        Assert.That(error!.ToString(), Does.Contain("is not configured; the workers need it"));
    }

    [Test]
    public async Task An_unknown_route_is_a_problem_with_a_correlation_id()
    {
        await Problem(Send(HttpMethod.Get, "/api/v1/nothing"), 404, "HTTP_ERROR");
        await Problem(Send(HttpMethod.Get, $"{Templates}/not-a-guid"), 404, "HTTP_ERROR");
    }
}
