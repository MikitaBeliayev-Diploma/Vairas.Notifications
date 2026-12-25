namespace Vairas.Notifications.Tests.Integrations;

/// <summary>What the answers of the owners of sources and contacts mean, and which of them are not believed.</summary>
[TestFixture, Category("Unit")]
public sealed class OwnerContractTests
{
    private Queue<HttpResponseMessage> responses = null!;
    private List<string> paths = null!;
    private HttpClient client = null!;

    [SetUp]
    public void CreateTransport()
    {
        responses = new();
        paths = [];
        client = new HttpClient(
            DependencyTransport.Answering(request =>
            {
                paths.Add(request.RequestUri!.AbsolutePath);
                return responses.Dequeue();
            })
        );
    }

    [TearDown]
    public void DisposeTransport()
    {
        client.Dispose();
    }

    [TestCase("HTTP_ERROR", false)]
    [TestCase("NOT_FOUND", true)]
    public async Task Generic_route_404_is_not_mistaken_for_a_deleted_source(string code, bool missing)
    {
        responses.Enqueue(DependencyTransport.Json(new { code }, HttpStatusCode.NotFound));
        var sources = new SourceFactClient(client, DependencyTransport.TokensOf("synthetic-workload"), Settings());

        if (missing)
        {
            Assert.That(
                await sources.FindSourceAsync(SourceProducers.Scheduling, Guid.NewGuid(), Guid.NewGuid(), default),
                Is.Null
            );
        }
        else
        {
            Assert.ThrowsAsync<ServiceUnavailableException>(async () =>
                await sources.FindSourceAsync(SourceProducers.Scheduling, Guid.NewGuid(), Guid.NewGuid(), default)
            );
        }
    }

    [Test]
    public async Task A_source_is_asked_of_its_own_service_under_its_own_route()
    {
        var school = Guid.NewGuid();
        var lesson = Guid.NewGuid();
        var assessment = Guid.NewGuid();
        var asked = new List<string>();
        using var routed = new HttpClient(
            DependencyTransport.Answering(request =>
            {
                asked.Add(request.RequestUri!.ToString());
                return DependencyTransport.Json(new { code = "NOT_FOUND" }, HttpStatusCode.NotFound);
            })
        );
        var sources = new SourceFactClient(routed, DependencyTransport.TokensOf("synthetic-workload"), Settings());

        await sources.FindSourceAsync(SourceProducers.Scheduling, school, lesson, default);
        await sources.FindSourceAsync(SourceProducers.Learning, school, assessment, default);

        Assert.Multiple(() =>
        {
            Assert.That(
                asked,
                Is.EqualTo(
                    new[]
                    {
                        $"https://scheduling.test/internal/v1/notifications/lessons/{lesson:D}?schoolId={school:D}",
                        $"https://learning.test/internal/v1/notifications/assessments/{assessment:D}?schoolId={school:D}",
                    }
                )
            );
            Assert.ThrowsAsync<BadRequestException>(async () =>
                await sources.FindSourceAsync("billing", school, lesson, default)
            );
        });
    }

    [Test]
    public async Task Contact_uses_verified_identity_email_and_ignores_unrelated_profile_revision_changes()
    {
        var user = Guid.NewGuid();
        var identity = Guid.NewGuid();
        async Task<ContactEvidence> Resolve(long profileRevision)
        {
            responses.Enqueue(
                DependencyTransport.Json(
                    new
                    {
                        userId = user,
                        identityId = identity,
                        active = true,
                        revision = profileRevision,
                    }
                )
            );
            responses.Enqueue(
                DependencyTransport.Json(
                    new
                    {
                        identityId = identity,
                        eligible = true,
                        email = "verified@example.test",
                        revision = new string('a', 64),
                        validUntil = DateTimeOffset.UtcNow.AddSeconds(30),
                    }
                )
            );
            return await Contacts().GetContactAsync(user, default);
        }

        var first = await Resolve(1);
        var changedName = await Resolve(2);

        Assert.That(first.Address, Is.EqualTo("verified@example.test"));
        Assert.That(first.Revision, Is.EqualTo(changedName.Revision));
        Assert.That(first.Eligible, Is.True);
        Assert.That(
            paths,
            Is.EqualTo(
                new[]
                {
                    $"/internal/v1/users/{user:D}/notification-binding",
                    $"/internal/v1/identities/{identity:D}/verified-email",
                    $"/internal/v1/users/{user:D}/notification-binding",
                    $"/internal/v1/identities/{identity:D}/verified-email",
                }
            )
        );
    }

    [Test]
    public void Missing_contact_route_is_unavailable_instead_of_ineligible()
    {
        responses.Enqueue(DependencyTransport.Json(new { code = "HTTP_ERROR" }, HttpStatusCode.NotFound));

        Assert.ThrowsAsync<ServiceUnavailableException>(async () =>
            await Contacts().GetContactAsync(Guid.NewGuid(), default)
        );
    }

    [Test]
    public async Task A_user_who_no_longer_exists_is_not_written_to()
    {
        var user = Guid.NewGuid();
        responses.Enqueue(DependencyTransport.Json(new { code = "NOT_FOUND" }, HttpStatusCode.NotFound));

        var result = await Contacts().GetContactAsync(user, default);

        Assert.That(result.Eligible, Is.False);
        Assert.That(result.Address, Is.Null);
        Assert.That(result.Revision, Is.EqualTo("removed"));
        Assert.That(paths, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Inactive_user_never_looks_up_or_uses_an_email()
    {
        var user = Guid.NewGuid();
        responses.Enqueue(
            DependencyTransport.Json(
                new
                {
                    userId = user,
                    identityId = Guid.NewGuid(),
                    active = false,
                    revision = 1,
                }
            )
        );

        var result = await Contacts().GetContactAsync(user, default);

        Assert.That(result.Eligible, Is.False);
        Assert.That(result.Address, Is.Null);
        Assert.That(paths, Has.Count.EqualTo(1));
    }

    [Test]
    public void Identity_binding_mismatch_is_not_accepted_as_a_verified_contact()
    {
        var user = Guid.NewGuid();
        var identity = Guid.NewGuid();
        responses.Enqueue(
            DependencyTransport.Json(
                new
                {
                    userId = user,
                    identityId = identity,
                    active = true,
                    revision = 1,
                }
            )
        );
        responses.Enqueue(
            DependencyTransport.Json(
                new
                {
                    identityId = Guid.NewGuid(),
                    eligible = true,
                    email = "other@example.test",
                    revision = new string('a', 64),
                    validUntil = DateTimeOffset.UtcNow.AddSeconds(30),
                }
            )
        );

        Assert.ThrowsAsync<ServiceUnavailableException>(async () => await Contacts().GetContactAsync(user, default));
    }

    [TestCase(-1)]
    [TestCase(120)]
    public void An_address_that_is_out_of_date_or_valid_for_too_long_is_not_believed(int validForSeconds)
    {
        var user = Guid.NewGuid();
        var identity = Guid.NewGuid();
        responses.Enqueue(
            DependencyTransport.Json(
                new
                {
                    userId = user,
                    identityId = identity,
                    active = true,
                    revision = 1,
                }
            )
        );
        responses.Enqueue(
            DependencyTransport.Json(
                new
                {
                    identityId = identity,
                    eligible = true,
                    email = "verified@example.test",
                    revision = new string('a', 64),
                    validUntil = DateTimeOffset.UtcNow.AddSeconds(validForSeconds),
                }
            )
        );

        Assert.ThrowsAsync<ServiceUnavailableException>(async () => await Contacts().GetContactAsync(user, default));
    }

    [Test]
    public async Task Recipients_are_asked_for_with_the_enrollments_and_the_teacher_of_the_source()
    {
        var school = Guid.NewGuid();
        var enrollment = Guid.NewGuid();
        var teacher = Guid.NewGuid();
        var student = Guid.NewGuid();
        var validUntil = new DateTimeOffset(2026, 11, 24, 12, 0, 30, TimeSpan.Zero);
        string? sent = null;
        using var recording = new HttpClient(
            DependencyTransport.AnsweringAsync(async request =>
            {
                sent = request.Method + " " + request.RequestUri + " " + await request.Content!.ReadAsStringAsync();
                return DependencyTransport.Json(
                    new
                    {
                        schoolId = school,
                        schoolName = "Synthetic school",
                        schoolRevision = 4,
                        userIds = new[] { student },
                        validUntil,
                    }
                );
            })
        );
        var recipients = new RecipientScopeClient(
            recording,
            DependencyTransport.TokensOf("synthetic-workload"),
            Settings()
        );
        var lesson = new SourceFact(
            school,
            Guid.NewGuid(),
            1,
            SourceKinds.Lesson,
            SourceStatuses.Scheduled,
            validUntil.AddDays(2),
            validUntil.AddDays(2).AddHours(1),
            [enrollment],
            teacher,
            null,
            null
        );

        var scope = await recipients.GetRecipientsAsync(lesson, default);

        Assert.Multiple(() =>
        {
            Assert.That(
                sent,
                Is.EqualTo(
                    "POST https://school.test/internal/v1/notifications/recipients "
                        + $"{{\"schoolId\":\"{school:D}\",\"enrollmentIds\":[\"{enrollment:D}\"],\"teacherId\":\"{teacher:D}\",\"kind\":\"Lesson\"}}"
                )
            );
            Assert.That(scope.SchoolId, Is.EqualTo(school));
            Assert.That(scope.SchoolName, Is.EqualTo("Synthetic school"));
            Assert.That(scope.SchoolRevision, Is.EqualTo(4));
            Assert.That(scope.UserIds, Is.EqualTo(new[] { student }));
            Assert.That(scope.ValidUntil, Is.EqualTo(validUntil));
            Assert.That(scope.TeacherUserIds, Is.Null, "An owner that does not name the teachers names none.");
        });
    }

    private ContactEvidenceClient Contacts()
    {
        return new(client, DependencyTransport.TokensOf("synthetic-workload"), Settings(), TimeProvider.System);
    }

    private static IOptions<DependencyOptions> Settings()
    {
        return Options.Create(
            new DependencyOptions
            {
                AuthBaseUrl = "https://authentication.test/",
                UserManagementBaseUrl = "https://users.test/",
                SchoolBaseUrl = "https://school.test/",
                SchedulingBaseUrl = "https://scheduling.test/",
                LearningBaseUrl = "https://learning.test/",
            }
        );
    }
}
