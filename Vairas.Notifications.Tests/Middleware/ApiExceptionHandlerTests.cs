namespace Vairas.Notifications.Tests.Middleware;

/// <summary>How an exception becomes an HTTP problem response.</summary>
[TestFixture, Category("Unit")]
public sealed class ApiExceptionHandlerTests
{
    private static async Task<(int Status, string Body)> Handle(
        Exception exception,
        CancellationToken aborted = default
    )
    {
        var http = new DefaultHttpContext { RequestAborted = aborted };
        http.Response.Body = new MemoryStream();
        await new ApiExceptionHandler(NullLogger<ApiExceptionHandler>.Instance).TryHandleAsync(
            http,
            exception,
            default
        );
        http.Response.Body.Position = 0;
        return (http.Response.StatusCode, await new StreamReader(http.Response.Body).ReadToEndAsync());
    }

    [Test]
    public async Task Each_application_category_maps_to_its_http_status_with_one_code_and_the_reason_as_title()
    {
        (VairasBaseException Exception, int Status, string Code)[] items =
        [
            (new BadRequestException(ErrorMessages.TemplateNotValid), 400, "VALIDATION_FAILED"),
            (new UnauthorizedException(ErrorMessages.SessionInvalid), 401, "AUTHENTICATION_REQUIRED"),
            (new ForbiddenException(ErrorMessages.SchoolInactive), 403, "ACCESS_DENIED"),
            (new NotFoundException(), 404, "NOT_FOUND"),
            (new ConflictException(ErrorMessages.RevisionConflict), 409, "RESOURCE_CONFLICT"),
            (new UnprocessableEntityException(), 422, "BUSINESS_RULE_REJECTED"),
            (new ServiceUnavailableException(ErrorMessages.AuthorityExpired), 503, "DEPENDENCY_UNAVAILABLE"),
        ];
        foreach (var item in items)
        {
            var (status, body) = await Handle(item.Exception);
            using var problem = JsonDocument.Parse(body);
            Assert.That(status, Is.EqualTo(item.Status));
            Assert.That(problem.RootElement.GetProperty("code").GetString(), Is.EqualTo(item.Code));
            Assert.That(problem.RootElement.GetProperty("title").GetString(), Is.EqualTo(item.Exception.Message));
        }
    }

    [Test]
    public async Task Unexpected_failures_are_a_generic_500_without_internal_details()
    {
        var (status, body) = await Handle(
            new InvalidOperationException(
                "23514 synthetic_check",
                new InvalidOperationException("secret-connection-detail")
            )
        );

        Assert.That(status, Is.EqualTo(500));
        Assert.That(body, Does.Contain("INTERNAL_ERROR"));
        Assert.That(body, Does.Not.Contain("secret-connection-detail"));
        Assert.That(body, Does.Not.Contain("synthetic_check"));
        Assert.That(body, Does.Not.Contain("23514"));
    }

    [Test]
    public async Task A_canceled_request_is_not_reported_as_a_server_error()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        var (status, body) = await Handle(new OperationCanceledException(), source.Token);

        Assert.That(body, Is.Empty);
        Assert.That(status, Is.Not.EqualTo(500));
    }
}
