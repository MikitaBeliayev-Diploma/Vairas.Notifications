namespace Vairas.Notifications.Tests.Api;

/// <summary>Who may act: the token, the session, the user profile, the school and its administrators.</summary>
[TestFixture, Category("Integration"), NonParallelizable]
public sealed class AuthorityApiTests : IntegrationTestBase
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
    public async Task Retry_reauthorizes_and_global_or_ended_memberships_do_not_grant_admin()
    {
        var operation = Guid.NewGuid();
        await Expect(HttpStatusCode.Created, CreateTemplate(Create, operation));
        Env.Dependencies.MembershipUser = Guid.NewGuid();
        await Problem(CreateTemplate(Create, operation), 403, "ACCESS_DENIED");
        Env.Dependencies.MembershipUser = null;
        Env.Dependencies.MembershipEnd = DateTimeOffset.UtcNow.AddSeconds(-1);
        await Problem(CreateTemplate(Create, operation), 403, "ACCESS_DENIED");
    }

    // Every refusal of one kind has the same code; the title of the problem says which check failed.
    [TestCase("session", 401, "AUTHENTICATION_REQUIRED")]
    [TestCase("profile", 403, "ACCESS_DENIED")]
    [TestCase("school", 403, "ACCESS_DENIED")]
    [TestCase("dependency", 503, "DEPENDENCY_UNAVAILABLE")]
    [TestCase("binding", 503, "DEPENDENCY_UNAVAILABLE")]
    public async Task Current_authorities_fail_closed(string failure, int status, string code)
    {
        Env.Dependencies.SessionActive = failure != "session";
        Env.Dependencies.UsersActive = failure != "profile";
        Env.Dependencies.SchoolActive = failure != "school";
        Env.Dependencies.Available = failure != "dependency";
        Env.Dependencies.SessionOfAnotherIdentity = failure == "binding";
        var title = failure switch
        {
            "session" => ErrorMessages.SessionInvalid,
            "profile" => ErrorMessages.UserInactive,
            "school" => ErrorMessages.SchoolInactive,
            _ => null,
        };

        await Problem(CreateTemplate(Create), status, code, title);
    }

    [Test]
    public async Task Jwt_authentication_rejects_missing_wrong_audience_and_missing_session_tokens()
    {
        using (var missing = await SendAnonymous(HttpMethod.Get, Templates))
        {
            Assert.That(missing.Headers.WwwAuthenticate.Single().Scheme, Is.EqualTo("Bearer"));
        }

        await Problem(SendAnonymous(HttpMethod.Get, Templates), 401, "AUTHENTICATION_REQUIRED");
        await Problem(
            Send(HttpMethod.Get, Templates, token: Env.Token("vairas-notifications-internal")),
            401,
            "AUTHENTICATION_REQUIRED"
        );
        await Problem(
            Send(HttpMethod.Get, Templates, token: Env.Token(withSession: false)),
            401,
            "AUTHENTICATION_REQUIRED",
            ErrorMessages.InvalidIdentity
        );
    }
}
