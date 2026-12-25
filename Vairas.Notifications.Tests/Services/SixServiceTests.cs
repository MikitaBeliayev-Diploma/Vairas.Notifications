namespace Vairas.Notifications.Tests.Services;

/// <summary>
/// Notifications next to the five services it depends on, all started from their sources: Authentication,
/// User Management, School Management, Scheduling and Learning Tracking. Nothing between them is replaced but the
/// network and the mail provider.
/// </summary>
[TestFixture, Category("Integration"), NonParallelizable]
public sealed class SixServiceTests
{
    [Test]
    public async Task Current_source_recipient_and_verified_contact_use_six_real_HTTP_pipelines_and_PostgreSQL()
    {
        var pg = (await SharedTestEnvironment.GetAsync()).Database;
        await pg.ClearAsync();
        await using var env = new SchoolEnvironment();
        env.ConfigureAuth = config =>
        {
            config["Authentication:WorkloadClients:notifications:SecretHash"] = config[
                "Authentication:WorkloadClients:school-management:SecretHash"
            ];
            var scopes = new DependencyOptions().Scope.Split(' ');
            for (var i = 0; i < scopes.Length; i++)
            {
                config[$"Authentication:WorkloadClients:notifications:Scopes:{i}"] = scopes[i];
            }
        };
        env.ConfigureUsers = services =>
            services.Configure<UserJwtOptions>(o => o.WorkloadClients["notifications"] = ["profiles.contact.read"]);
        env.ConfigureSchool = config =>
            config["Authentication:WorkloadClients:notifications:0"] = "school.notifications.read";
        await env.StartAsync();
        var school = await env.SeedSchool(targetTeacher: true);
        var student = Guid.NewGuid();
        var teacher = Guid.NewGuid();
        var enrollment = Guid.NewGuid();
        var group = Guid.NewGuid();
        var branch = Guid.NewGuid();
        // Retained synthetic owner fixtures. Auth accounts/email verification were created through real handlers above.
        await SchoolEnvironment.Sql(
            env.UserOwner,
            $"INSERT INTO student_profile(student_id,user_id,created_at) VALUES('{student}','{env.Outsider.UserId}',clock_timestamp()); INSERT INTO teacher_profile(teacher_id,user_id,created_at) VALUES('{teacher}','{env.Target.UserId}',clock_timestamp())"
        );
        using (var db = env.OwnerDb())
        {
            var op = await db.Set<SchoolDomain.SchoolOperation>().SingleAsync(x => x.SchoolId == school);
            db.Add(
                new SchoolDomain.SchoolMembership
                {
                    MembershipId = Guid.NewGuid(),
                    SchoolId = school,
                    UserId = env.Outsider.UserId,
                    Role = SchoolDomain.SchoolRole.Student,
                    StartedAt = DateTimeOffset.UtcNow.AddDays(-1),
                    Revision = 1,
                    LastOperationId = op.OperationId,
                }
            );
            db.Add(
                new SchoolDomain.StudentEnrollment
                {
                    EnrollmentId = enrollment,
                    SchoolId = school,
                    StudentId = student,
                    CategoryCode = "B",
                    StartedAt = DateTimeOffset.UtcNow.AddDays(-1),
                    StatusChangedAt = DateTimeOffset.UtcNow.AddDays(-1),
                    Status = SchoolDomain.EnrollmentStatus.Active,
                    Revision = 1,
                    LastOperationId = op.OperationId,
                }
            );
            await db.SaveChangesAsync();
        }

        await using var sources = new NeighbourDatabases(pg.AdminConnection);
        var scheduling = await sources.CreateAsync(
            "sched",
            "v_scheduling_migration",
            ["v_scheduling_runtime", "v_scheduling_reservation_authority", "v_scheduling_outbox"],
            "Vairas.Scheduling",
            ["database-roles.sql", "reliability-grants.sql", "review-grants.sql"],
            async (owner, _) =>
            {
                await using var db = SchedulingDb(owner);
                await db.Database.MigrateAsync();
            }
        );
        var learning = await sources.CreateAsync(
            "learn",
            "v_learning_tracking_migration",
            ["v_learning_tracking_runtime", "v_learning_tracking_delivery"],
            "Vairas.LearningTracking",
            ["canonical-roles.sql", "reliability-grants.sql"],
            async (owner, roles) =>
            {
                await using var db = new LearningDbContext(
                    LearningDatabase
                        .UseLearning(new DbContextOptionsBuilder<LearningDbContext>(), owner)
                        .AddInterceptors(new MigrationRoleMapping(roles))
                        .Options
                );
                await db.Database.MigrateAsync();
            }
        );
        var lessonId = Guid.NewGuid();
        var starts = DateTimeOffset.UtcNow.AddDays(2);
        var lesson = new SchedulingDomain.Lesson
        {
            Id = lessonId,
            SchoolId = school,
            Kind = SchedulingDomain.LessonKind.Theory,
            GroupId = group,
            GroupMembershipRevision = 1,
            BranchId = branch,
            TeacherId = teacher,
            CategoryCode = "B",
            StartsAt = starts,
            EndsAt = starts.AddHours(1),
            Status = SchedulingDomain.LessonStatus.Scheduled,
            Revision = 1,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        await using (var db = SchedulingDb(scheduling.Owner))
        {
            await db.Database.OpenConnectionAsync();
            await ((NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();
            db.Add(lesson);
            db.Add(
                new SchedulingDomain.LessonParticipant
                {
                    LessonId = lessonId,
                    EnrollmentId = enrollment,
                    StudentId = student,
                    MembershipRevision = 1,
                    IsActive = true,
                }
            );
            await db.SaveChangesAsync();
        }

        var assessment = Guid.NewGuid();
        var assessed = DateTimeOffset.UtcNow.AddMinutes(-1);
        await SeedLearning(
            learning.Owner,
            school,
            student,
            teacher,
            enrollment,
            assessment,
            assessed,
            env.Target.UserId
        );
        await using var schedulingFactory = new NeighbourServiceFactory<SchedulingProgram>(
            Path.Combine(RepositoryFiles.Root, "../Vairas.Scheduling/Vairas.Scheduling"),
            new() { ["ConnectionStrings:Scheduling"] = scheduling.Runtime, ["Dependencies:ClientSecret"] = env.Secret },
            env,
            ["User", "Workload"]
        );
        await using var learningFactory = new NeighbourServiceFactory<LearningProgram>(
            Path.Combine(RepositoryFiles.Root, "../Vairas.LearningTracking/Vairas.LearningTracking"),
            new()
            {
                ["ConnectionStrings:LearningTracking"] = learning.Runtime,
                ["Dependencies:ClientSecret"] = env.Secret,
            },
            env,
            ["User", "Workload"]
        );
        env.Scheduling = schedulingFactory.CreateClient(new() { BaseAddress = new Uri("https://localhost:7300") });
        env.Learning = learningFactory.CreateClient(new() { BaseAddress = new Uri("https://localhost:7500") });
        var submissions = 0;
        var provider = new Mock<IEmailProvider>();
        provider
            .Setup(x =>
                x.SubmitAsync(It.IsAny<Notification>(), It.IsAny<DeliveryAttempt>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(() =>
            {
                Interlocked.Increment(ref submissions);
                return new ProviderAnswer(SubmissionOutcome.Accepted, "synthetic-gmail-id");
            });
        await using var notificationFactory = new NeighbourServiceFactory<NotificationsProgram>(
            Path.Combine(RepositoryFiles.Root, "Vairas.Notifications"),
            new()
            {
                ["ConnectionStrings:Notifications"] = pg.RuntimeConnection,
                ["ConnectionStrings:Delivery"] = pg.WorkerConnection,
                ["Dependencies:ClientSecret"] = env.Secret,
                ["Delivery:ApplicationOrigin"] = "https://vairas.test",
            },
            env,
            [JwtBearerDefaults.AuthenticationScheme],
            provider.Object
        );
        using var client = notificationFactory.CreateClient(new() { BaseAddress = new Uri("https://localhost:7600") });
        await using var scope = notificationFactory.Services.CreateAsyncScope();
        await using var channel = await SourceEventChannel.CreateAsync(notificationFactory.Services, pg);
        var scheduled = SchedulingEvents.Create(lesson, SourceEvents.LessonScheduled, DateTimeOffset.UtcNow);
        var lessonMessage = new SourceMessage(
            scheduled.Id,
            scheduled.EventType,
            1,
            SourceProducers.Scheduling,
            school,
            lessonId,
            1,
            scheduled.OccurredAt,
            "six-service-lesson",
            scheduled.Payload
        );
        await channel.DeliverAsync(lessonMessage);
        var assessmentMessage = new SourceMessage(
            Guid.NewGuid(),
            SourceEvents.AssessmentPassed,
            1,
            SourceProducers.Learning,
            school,
            assessment,
            1,
            DateTimeOffset.UtcNow,
            "six-service-assessment",
            JsonSerializer.Serialize(
                new
                {
                    schoolId = school,
                    enrollmentId = enrollment,
                    assessmentId = assessment,
                    assessedAt = assessed,
                },
                StoredJson.Options
            )
        );
        await channel.DeliverAsync(assessmentMessage);
        Directory.CreateDirectory(Path.Combine(RepositoryFiles.Root, "evidence"));
        var samples = new[] { lessonMessage, assessmentMessage }.Select(m => new
        {
            headers = new
            {
                eventId = m.EventId,
                eventType = m.EventType,
                eventVersion = m.EventVersion,
                producer = m.Producer,
                aggregateId = m.SourceId,
                aggregateVersion = m.SourceRevision,
                occurredAt = m.OccurredAt,
                correlationId = m.CorrelationId,
            },
            payload = JsonDocument.Parse(m.Payload).RootElement.Clone(),
        });
        await File.WriteAllTextAsync(
            Path.Combine(RepositoryFiles.Root, "evidence/source-event-samples.json"),
            JsonSerializer.Serialize(
                new { origin = "six real HTTP pipelines and PostgreSQL, synthetic owner facts", events = samples },
                StoredJson.Options
            )
        );
        List<Notification> rows;
        await using (var db = pg.OwnerDb())
        {
            rows = await db.Notifications.AsNoTracking().Where(x => x.SchoolId == school).ToListAsync();
        }

        Assert.That(
            rows,
            Has.Count.EqualTo(5),
            "Student and teacher lesson notices/reminders, plus a student-only assessment notice."
        );
        foreach (var row in rows)
        {
            Assert.That(
                row.DestinationAddress,
                Does.EndWith("@example.test"),
                "Authentication verified this address; UM's optional profile email is null."
            );
            Assert.That(row.ContactRevision, Has.Length.EqualTo(64));
            Assert.That(row.RecipientUserId, Is.AnyOf(env.Outsider.UserId, env.Target.UserId));
        }

        foreach (var row in rows)
        {
            // Every delivery step runs in a scope of its own, as the delivery worker runs it.
            await using var step = notificationFactory.Services.CreateAsyncScope();
            await step
                .ServiceProvider.GetRequiredService<IDeliveryProcessor>()
                .ProcessAsync(new(school, row.NotificationId), default);
        }

        Assert.That(submissions, Is.EqualTo(3), "Only immediate messages are due; reminders remain queued.");
        // Revocation in the real UM store affects the next fresh contact/relationship read.
        await SchoolEnvironment.Sql(
            env.UserOwner,
            $"UPDATE user_profile SET status='Inactive',revision=revision+1,updated_at=GREATEST(clock_timestamp(),updated_at) WHERE user_id='{env.Outsider.UserId}'"
        );
        var contact = await scope
            .ServiceProvider.GetRequiredService<IContactEvidenceClient>()
            .GetContactAsync(env.Outsider.UserId, default);
        Assert.That(contact.Eligible, Is.False);
        // A public human token cannot invoke any new internal projection, even with a matching public audience.
        foreach (
            var (http, route) in new[]
            {
                (env.Auth, $"/internal/v1/identities/{env.Target.Tokens.IdentityId}/verified-email"),
                (env.Users, $"/internal/v1/users/{env.Target.UserId}/notification-binding"),
                (env.Scheduling, $"/internal/v1/notifications/lessons/{lessonId}?schoolId={school}"),
                (env.Learning, $"/internal/v1/notifications/assessments/{assessment}?schoolId={school}"),
            }
        )
        {
            using var denied = await SchoolEnvironment.Send(http, HttpMethod.Get, route, env.Target.Tokens.AccessToken);
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }

        using (
            var denied = await SchoolEnvironment.Send(
                env.Client,
                HttpMethod.Post,
                "/internal/v1/notifications/recipients",
                env.Target.Tokens.AccessToken,
                new
                {
                    schoolId = school,
                    enrollmentIds = new[] { enrollment },
                    teacherId = teacher,
                    kind = "Lesson",
                }
            )
        )
        {
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }

        Assert.That(
            await scope
                .ServiceProvider.GetRequiredService<ISourceFactClient>()
                .FindSourceAsync(SourceProducers.Scheduling, Guid.NewGuid(), lessonId, default),
            Is.Null
        );
        // School runs here without its Scheduling dependency, and its document then omits the success responses of the
        // coordinated commands. That reduced document is not the provider contract, so the copy comes from the owner export.
        var schoolContract = Path.Combine(
            RepositoryFiles.Root,
            "../Vairas.SchoolManagement/api/school-management.openapi.json"
        );
        if (File.Exists(schoolContract))
        {
            Directory.CreateDirectory(Path.Combine(RepositoryFiles.Root, "api/providers"));
            File.Copy(
                schoolContract,
                Path.Combine(RepositoryFiles.Root, "api/providers/school-management.openapi.json"),
                true
            );
        }

        foreach (
            var (http, file) in new[]
            {
                (env.Auth, "authentication"),
                (env.Users, "user-management"),
                (env.Scheduling, "scheduling"),
                (env.Learning, "learning-tracking"),
            }
        )
        {
            using var response = await http.GetAsync("/openapi/v1.json");
            Assert.That(response.IsSuccessStatusCode, Is.True, await response.Content.ReadAsStringAsync());
            Directory.CreateDirectory(Path.Combine(RepositoryFiles.Root, "api/providers"));
            await File.WriteAllTextAsync(
                Path.Combine(RepositoryFiles.Root, $"api/providers/{file}.openapi.json"),
                await response.Content.ReadAsStringAsync()
            );
        }
    }

    private static SchedulingDbContext SchedulingDb(string owner)
    {
        return new(SchedulingDatabase.UseScheduling(new DbContextOptionsBuilder<SchedulingDbContext>(), owner).Options);
    }

    /// <summary>Writes a recorded and passed assessment of the student into the database of Learning Tracking.</summary>
    private static async Task SeedLearning(
        string owner,
        Guid school,
        Guid student,
        Guid teacher,
        Guid enrollment,
        Guid assessment,
        DateTimeOffset at,
        Guid actor
    )
    {
        await using var db = new LearningDbContext(
            LearningDatabase.UseLearning(new DbContextOptionsBuilder<LearningDbContext>(), owner).Options
        );
        await db.Database.OpenConnectionAsync();
        await ((NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL DEFERRED");
        var program = Guid.NewGuid();
        var version = Guid.NewGuid();
        var definition = Guid.NewGuid();
        var definitionVersion = Guid.NewGuid();
        db.Add(
            new LearningDomain.TrainingProgram
            {
                Id = program,
                SchoolId = school,
                CategoryCode = "B",
                Name = "Synthetic",
                CreatedAt = at.AddDays(-2),
                Revision = 1,
            }
        );
        await db.SaveChangesAsync();
        db.Add(
            new LearningDomain.TrainingProgramVersion
            {
                Id = version,
                SchoolId = school,
                ProgramId = program,
                Version = 1,
                Status = LearningDomain.ProgramStatus.Draft,
                PathwayCode = "synthetic",
                TheoryMinutesPerUnit = 60,
                PracticalMinutesPerUnit = 60,
                EffectiveFrom = new(2026, 1, 1),
                CreatedBy = actor,
                CreatedAt = at.AddDays(-2),
            }
        );
        await db.SaveChangesAsync();
        db.Add(
            new LearningDomain.AssessmentDefinition
            {
                Id = definition,
                SchoolId = school,
                ProgramId = program,
                Code = "synthetic",
            }
        );
        await db.SaveChangesAsync();
        db.Add(
            new LearningDomain.AssessmentDefinitionVersion
            {
                Id = definitionVersion,
                SchoolId = school,
                DefinitionId = definition,
                ProgramId = program,
                ProgramVersionId = version,
                Name = "Synthetic assessment",
                TrainingKind = LearningDomain.TrainingKind.Theory,
                Stage = LearningDomain.AssessmentStage.Midterm,
                MinimumMark = 0,
                MaximumMark = 10,
                PassingMark = 7,
            }
        );
        await db.SaveChangesAsync();
        db.Add(
            new LearningDomain.StudentTraining
            {
                Id = enrollment,
                SchoolId = school,
                StudentId = student,
                CategoryCode = "B",
                ProgramVersionId = version,
                ProgramAssignedAt = at.AddDays(-1),
                ProgramAssignedBy = actor,
                DependencyRevision = 1,
                CreatedAt = at.AddDays(-1),
            }
        );
        await db.SaveChangesAsync();
        db.Add(
            new LearningDomain.Assessment
            {
                Id = assessment,
                SchoolId = school,
                EnrollmentId = enrollment,
                ProgramVersionId = version,
                DefinitionVersionId = definitionVersion,
                AttemptNumber = 1,
                Revision = 1,
            }
        );
        db.Add(
            new LearningDomain.AssessmentResultVersion
            {
                Id = Guid.NewGuid(),
                SchoolId = school,
                AssessmentId = assessment,
                EnrollmentId = enrollment,
                DefinitionVersionId = definitionVersion,
                Version = 1,
                CommandId = Guid.NewGuid(),
                Status = LearningDomain.ResultStatus.Recorded,
                AssessorId = teacher,
                AssessedAt = at,
                RecordedBy = actor,
                RecordedAt = at,
                Mark = 8,
                Outcome = LearningDomain.Outcome.Passed,
            }
        );
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
