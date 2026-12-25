namespace Vairas.Notifications.Tests.Infrastructure;

/// <summary>
/// Stands in for the five neighbour services at the HTTP level: Authentication, User Management, School Management,
/// Scheduling and Learning Tracking. It runs in memory and is the transport of the outgoing HTTP client of the
/// service under test, so the real clients, the workload token provider and the actor factory run in every
/// integration test. Each neighbour answers only on its own host name: a client that calls the wrong service gets
/// 404. Tests change the answers only between requests.
/// </summary>
public sealed class DependencyServer : IAsyncDisposable
{
    public const string AuthenticationUrl = "https://authentication.test";
    public const string UserManagementUrl = "https://user-management.test";
    public const string SchoolManagementUrl = "https://school-management.test";
    public const string SchedulingUrl = "https://scheduling.test";
    public const string LearningTrackingUrl = "https://learning-tracking.test";
    public const string ClientId = "notifications";
    public const string ClientSecret = "synthetic-test-credential";
    public const string UserAudience = "vairas-notifications";
    public const string DefaultEmail = "synthetic@example.test";
    private const string WorkloadToken = "synthetic-workload-token";
    private const string SigningKeyId = "notifications-integration-test";
    private static readonly JsonSerializerOptions Json = StoredJson.Options;
    private readonly RSA rsa = RSA.Create(2048);
    private WebApplication? app;

    /// <summary>When false, every neighbour answers 503 to everything but the description of the token issuer.</summary>
    public bool Available { get; set; } = true;

    /// <summary>Authentication: whether the session of a user token is still open.</summary>
    public bool SessionActive { get; set; } = true;

    /// <summary>Authentication: when set, the answer about a session names another identity than was asked about.</summary>
    public bool SessionOfAnotherIdentity { get; set; }

    /// <summary>Authentication: the confirmed address of every identity; null when there is none.</summary>
    public string? Email { get; set; } = DefaultEmail;

    public bool EmailEligible { get; set; } = true;

    /// <summary>Authentication: the revision of the address, a SHA-256 hash in hexadecimal.</summary>
    public string EmailRevision { get; set; } = new('1', 64);

    /// <summary>User Management: the identity of a user token and the user profile that belongs to it.</summary>
    public Dictionary<Guid, Guid> Users { get; } = [];

    /// <summary>User Management: when false, every user is deactivated.</summary>
    public bool UsersActive { get; set; } = true;

    public bool SchoolActive { get; set; } = true;

    /// <summary>School Management: the caller administers the school and may read its memberships.</summary>
    public bool Administrator { get; set; } = true;

    /// <summary>School Management: the user named in the administrator membership; the caller when null.</summary>
    public Guid? MembershipUser { get; set; }

    /// <summary>School Management: when the administrator membership ended; null while it lasts.</summary>
    public DateTimeOffset? MembershipEnd { get; set; }

    /// <summary>School Management: the users who are told about the source, and those of them who teach it.</summary>
    public Guid[] Recipients { get; set; } = [];

    public Guid[] TeacherRecipients { get; set; } = [];

    /// <summary>
    /// Scheduling or Learning Tracking: the lesson or the assessment the owner knows. Any other source, and every
    /// source when this is null, does not exist.
    /// </summary>
    public SourceFact? Source { get; set; }

    /// <summary>For how many seconds the recipients and the addresses may be used after they were asked for.</summary>
    public int EvidenceSeconds { get; set; } = 30;

    public async Task StartAsync()
    {
        // An empty builder reads no configuration files, so the settings of the service under test in the output
        // folder (allowed hosts, for one) do not apply to this server.
        var builder = WebApplication.CreateEmptyBuilder(new());
        builder.WebHost.UseTestServer();
        builder.Services.AddRoutingCore();
        app = builder.Build();
        app.Use(RefuseWhenUnavailableAsync);
        app.Use(RequireWorkloadTokenAsync);
        MapAuthentication(app);
        MapUserManagement(app);
        MapSchoolManagement(app);
        MapSources(app);
        await app.StartAsync();
    }

    /// <summary>A transport that delivers requests to this server without a network.</summary>
    public HttpMessageHandler CreateHandler()
    {
        return app!.GetTestServer().CreateHandler();
    }

    /// <summary>Puts every answer back to its default: everybody is active, nobody is told about anything.</summary>
    public void Reset()
    {
        Available = true;
        SessionActive = true;
        SessionOfAnotherIdentity = false;
        Email = DefaultEmail;
        EmailEligible = true;
        EmailRevision = new('1', 64);
        Users.Clear();
        UsersActive = true;
        SchoolActive = true;
        Administrator = true;
        MembershipUser = null;
        MembershipEnd = null;
        Recipients = [];
        TeacherRecipients = [];
        Source = null;
        EvidenceSeconds = 30;
    }

    /// <summary>
    /// The revision the service under test gives the contact of a user: it is made of the identity the user signs
    /// in with and the revision of the address of that identity.
    /// </summary>
    public string ContactRevisionOf(Guid userId)
    {
        return Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes($"{IdentityOf(userId):D}|{EmailRevision}"))
        );
    }

    /// <summary>
    /// Signs a user token as Authentication would. The service under test reads the public key from this server.
    /// Without <paramref name="sessionId"/> the token names no session.
    /// </summary>
    public string Token(Guid identityId, Guid? sessionId, string audience = UserAudience)
    {
        var claims = new List<Claim> { new("sub", identityId.ToString("D")) };
        if (sessionId is not null)
        {
            claims.Add(new("sid", sessionId.Value.ToString("D")));
        }

        var token = new JwtSecurityToken(
            AuthenticationUrl,
            audience,
            claims,
            DateTime.UtcNow.AddMinutes(-1),
            DateTime.UtcNow.AddMinutes(10),
            new SigningCredentials(new RsaSecurityKey(rsa) { KeyId = SigningKeyId }, SecurityAlgorithms.RsaSha256)
        );
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public async ValueTask DisposeAsync()
    {
        if (app is not null)
        {
            await app.DisposeAsync();
        }

        rsa.Dispose();
    }

    private static string Host(string url)
    {
        return new Uri(url).Host;
    }

    /// <summary>The identity a user signs in with: the one of the token, or one with the identifier of the user.</summary>
    private Guid IdentityOf(Guid userId)
    {
        var known = Users.Where(x => x.Value == userId).Select(x => (Guid?)x.Key).FirstOrDefault();
        return known ?? userId;
    }

    private Task RefuseWhenUnavailableAsync(HttpContext http, RequestDelegate next)
    {
        if (
            !Available
            && !http.Request.Path.StartsWithSegments("/.well-known")
            && !http.Request.Path.StartsWithSegments("/jwks")
        )
        {
            http.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return Task.CompletedTask;
        }

        return next(http);
    }

    /// <summary>Internal routes of every neighbour accept only the workload token this server issued.</summary>
    private static Task RequireWorkloadTokenAsync(HttpContext http, RequestDelegate next)
    {
        if (
            http.Request.Path.StartsWithSegments("/internal")
            && http.Request.Headers.Authorization != "Bearer " + WorkloadToken
        )
        {
            http.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        return next(http);
    }

    private void MapAuthentication(WebApplication app)
    {
        var authentication = app.MapGroup("").RequireHost(Host(AuthenticationUrl));
        authentication.MapGet("/.well-known/openid-configuration", DescribeIssuer);
        authentication.MapGet("/jwks", PublishSigningKey);
        // The cast keeps the answer: without it the method would be taken for a plain request delegate.
        authentication.MapPost("/connect/token", (Delegate)IssueWorkloadTokenAsync);
        authentication.MapPost("/internal/v1/sessions/validate", ValidateSession);
        authentication.MapGet("/internal/v1/identities/{identityId:guid}/verified-email", ReadVerifiedEmail);
    }

    private void MapUserManagement(WebApplication app)
    {
        var userManagement = app.MapGroup("").RequireHost(Host(UserManagementUrl));
        userManagement.MapGet("/api/v1/users/me", ReadSelfProfile);
        userManagement.MapGet("/internal/v1/users/{userId:guid}/notification-binding", ReadNotificationBinding);
    }

    private void MapSchoolManagement(WebApplication app)
    {
        var schoolManagement = app.MapGroup("").RequireHost(Host(SchoolManagementUrl));
        schoolManagement.MapGet("/api/v1/schools/{schoolId:guid}", ReadSchool);
        schoolManagement.MapGet("/api/v1/schools/{schoolId:guid}/memberships", ReadMemberships);
        schoolManagement.MapPost("/internal/v1/notifications/recipients", ReadRecipients);
    }

    private void MapSources(WebApplication app)
    {
        app.MapGet("/internal/v1/notifications/lessons/{sourceId:guid}", (Guid sourceId, Guid schoolId) =>
                ReadSource(SourceKinds.Lesson, sourceId, schoolId)
            )
            .RequireHost(Host(SchedulingUrl));
        app.MapGet("/internal/v1/notifications/assessments/{sourceId:guid}", (Guid sourceId, Guid schoolId) =>
                ReadSource(SourceKinds.Assessment, sourceId, schoolId)
            )
            .RequireHost(Host(LearningTrackingUrl));
    }

    private static IResult DescribeIssuer()
    {
        return Results.Json(
            new
            {
                issuer = AuthenticationUrl,
                jwks_uri = AuthenticationUrl + "/jwks",
                authorization_endpoint = AuthenticationUrl + "/authorize",
                token_endpoint = AuthenticationUrl + "/connect/token",
            }
        );
    }

    private IResult PublishSigningKey()
    {
        var key = JsonWebKeyConverter.ConvertFromRSASecurityKey(
            new RsaSecurityKey(rsa.ExportParameters(false)) { KeyId = SigningKeyId }
        );
        return Results.Json(
            new
            {
                keys = new[]
                {
                    new
                    {
                        kty = key.Kty,
                        kid = key.Kid,
                        n = key.N,
                        e = key.E,
                        alg = "RS256",
                        use = "sig",
                    },
                },
            }
        );
    }

    private static async Task<IResult> IssueWorkloadTokenAsync(HttpContext http)
    {
        var form = await http.Request.ReadFormAsync();
        if (
            form["grant_type"] != "client_credentials"
            || form["client_id"] != ClientId
            || form["client_secret"] != ClientSecret
        )
        {
            return Results.Unauthorized();
        }

        return Results.Json(
            new
            {
                access_token = WorkloadToken,
                token_type = "Bearer",
                expires_in = 3600,
            }
        );
    }

    private IResult ValidateSession(JsonElement request)
    {
        return Results.Json(
            new
            {
                active = SessionActive,
                identityId = SessionOfAnotherIdentity ? Guid.NewGuid() : request.GetProperty("identityId").GetGuid(),
                sessionId = request.GetProperty("sessionId").GetGuid(),
                validUntil = DateTimeOffset.UtcNow.AddMinutes(1),
            }
        );
    }

    private IResult ReadVerifiedEmail(Guid identityId)
    {
        return Results.Json(
            new
            {
                identityId,
                eligible = EmailEligible,
                email = Email,
                revision = EmailRevision,
                validUntil = DateTimeOffset.UtcNow.AddSeconds(EvidenceSeconds),
            }
        );
    }

    /// <summary>
    /// A route that is called with the token of the user. The service under test has already checked its
    /// signature, so this server only reads who the user is.
    /// </summary>
    private IResult ReadSelfProfile(HttpContext http)
    {
        if (FindCaller(http) is not { } userId)
        {
            return Results.Unauthorized();
        }

        return Results.Json(new { userId, status = UsersActive ? "Active" : "Inactive" });
    }

    private IResult ReadNotificationBinding(Guid userId)
    {
        return Results.Json(
            new
            {
                userId,
                identityId = IdentityOf(userId),
                active = UsersActive,
                revision = 1,
            }
        );
    }

    private IResult ReadSchool(Guid schoolId, HttpContext http)
    {
        if (FindCaller(http) is null)
        {
            return Results.Unauthorized();
        }

        return Results.Json(new { schoolId, status = SchoolActive ? "Active" : "Inactive" });
    }

    /// <summary>Only an administrator may read the memberships of a school; anybody else is told there is no such list.</summary>
    private IResult ReadMemberships(Guid schoolId, HttpContext http)
    {
        if (FindCaller(http) is not { } userId)
        {
            return Results.Unauthorized();
        }

        if (!Administrator)
        {
            return Results.NotFound();
        }

        return Results.Json(
            new[]
            {
                new
                {
                    userId = MembershipUser ?? userId,
                    role = "Administrator",
                    startedAt = DateTimeOffset.UtcNow.AddDays(-1),
                    endedAt = MembershipEnd,
                },
            }
        );
    }

    private IResult ReadRecipients(JsonElement request)
    {
        return Results.Json(
            new
            {
                schoolId = request.GetProperty("schoolId").GetGuid(),
                schoolName = "Synthetic school",
                schoolRevision = 1,
                userIds = Recipients,
                validUntil = DateTimeOffset.UtcNow.AddSeconds(EvidenceSeconds),
                teacherUserIds = TeacherRecipients,
            }
        );
    }

    /// <summary>An owner says that a source does not exist with a problem that carries the code NOT_FOUND.</summary>
    private IResult ReadSource(string kind, Guid sourceId, Guid schoolId)
    {
        if (
            Source is not { } source
            || source.Kind != kind
            || source.SourceId != sourceId
            || source.SchoolId != schoolId
        )
        {
            return Results.Json(new { code = "NOT_FOUND" }, statusCode: StatusCodes.Status404NotFound);
        }

        return Results.Json(source, Json);
    }

    /// <summary>The user profile of the identity a user token names; null without such a token or profile.</summary>
    private Guid? FindCaller(HttpContext http)
    {
        var authorization = http.Request.Headers.Authorization.ToString();
        var tokens = new JwtSecurityTokenHandler();
        if (
            authorization.StartsWith("Bearer ", StringComparison.Ordinal)
            && tokens.CanReadToken(authorization[7..])
            && Guid.TryParse(tokens.ReadJwtToken(authorization[7..]).Subject, out var identityId)
            && Users.TryGetValue(identityId, out var userId)
        )
        {
            return userId;
        }

        return null;
    }
}
