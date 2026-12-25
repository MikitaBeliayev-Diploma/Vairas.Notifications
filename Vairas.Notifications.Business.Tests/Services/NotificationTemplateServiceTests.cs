namespace Vairas.Notifications.Business.Tests.Services;

[TestFixture, Category("Unit")]
public sealed class NotificationTemplateServiceTests : BusinessTestBase
{
    [Test]
    public async Task Admission_uses_application_clock_independently_of_database_clock()
    {
        DatabaseLag = TimeSpan.FromMinutes(5);

        Assert.That(await TemplateService.ListTemplatesAsync(School, Administrator, default), Is.Empty);
        Assert.ThrowsAsync<NotFoundException>(async () =>
            await TemplateService.GetTemplateAsync(School, Guid.NewGuid(), Administrator, default)
        );
        Assert.ThrowsAsync<NotFoundException>(async () =>
            await StatusService.GetStatusAsync(School, Guid.NewGuid(), Administrator, default)
        );
        Assert.That(DatabaseClockReads, Is.Zero, "Authority TTL must not depend on another machine's clock.");
    }

    [Test]
    public async Task An_admission_issued_just_before_a_small_backward_clock_step_is_still_accepted()
    {
        // Issued for 30 seconds; the clock then stepped back by up to a second, so it looks valid for 31.
        var actor = new NotificationActor(School, Admin, true, Start.AddSeconds(31), "verified");

        Assert.That(await TemplateService.ListTemplatesAsync(School, actor, default), Is.Not.Null);
    }

    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(32)]
    public void Expired_or_unbounded_admissions_are_denied(int seconds)
    {
        var actor = new NotificationActor(School, Admin, true, Start.AddSeconds(seconds), "verified");

        AssertRule<ServiceUnavailableException>(
            async () => await TemplateService.ListTemplatesAsync(School, actor, default),
            ErrorMessages.AuthorityExpired
        );
    }

    [TestCase("school")]
    [TestCase("user")]
    [TestCase("admin")]
    [TestCase("basis")]
    public void Invalid_actor_admission_never_opens_a_transaction(string failure)
    {
        var actor = new NotificationActor(
            failure == "school" ? Guid.NewGuid() : School,
            failure == "user" ? Guid.Empty : Admin,
            failure != "admin",
            Start.AddSeconds(20),
            failure == "basis" ? "" : "verified"
        );

        Assert.ThrowsAsync<ForbiddenException>(async () =>
            await TemplateService.ListTemplatesAsync(School, actor, default)
        );
        Assert.That(Transactions, Is.Empty);
    }

    [Test]
    public void Empty_resource_and_operation_ids_are_validation_errors()
    {
        Assert.ThrowsAsync<BadRequestException>(async () =>
            await TemplateService.GetTemplateAsync(School, Guid.Empty, Administrator, default)
        );
        Assert.ThrowsAsync<BadRequestException>(async () =>
            await TemplateService.CreateTemplateAsync(Create(Guid.Empty, "a", "b"), Administrator, default)
        );
        Assert.ThrowsAsync<BadRequestException>(async () =>
            await TemplateService.ListTemplatesAsync(Guid.Empty, Administrator, default)
        );
        Assert.That(Transactions, Is.Empty);
    }

    [Test]
    public void Domain_template_validation_is_translated_at_the_application_boundary()
    {
        var error = Assert.ThrowsAsync<BadRequestException>(async () =>
            await TemplateService.CreateTemplateAsync(Create(Guid.NewGuid(), "", ""), Administrator, default)
        );

        Assert.That(error!.Message, Is.EqualTo(ErrorMessages.TemplateNotValid));
        Assert.That(Commits, Is.Zero);
        Assert.That(TemplateRows, Is.Empty);
    }

    [Test]
    public async Task A_created_template_is_saved_with_its_receipt_in_one_write_transaction()
    {
        var command = Create(Guid.NewGuid(), "Lesson at {{startsAt}}", "{{schoolName}} {{appLink}}");

        var answer = await TemplateService.CreateTemplateAsync(command, Administrator, default);

        var receipt = ReceiptRows.Single();
        Assert.Multiple(() =>
        {
            Assert.That(answer.Replayed, Is.False);
            Assert.That(answer.OperationId, Is.EqualTo(command.OperationId));
            Assert.That(
                answer.Resource.TemplateId,
                Is.EqualTo(command.OperationId),
                "The operation names the template."
            );
            Assert.That(answer.Resource.Status, Is.EqualTo(TemplateStatus.Active));
            Assert.That(answer.Resource.Revision, Is.EqualTo(1));
            Assert.That(answer.Resource.Audience, Is.EqualTo(TemplateAudiences.All));
            Assert.That(TemplateRows.Single().SubjectTemplate, Is.EqualTo("Lesson at {{startsAt}}"));
            Assert.That(receipt.CommandName, Is.EqualTo(CommandNames.CreateTemplate));
            Assert.That(receipt.ActorUserId, Is.EqualTo(Admin));
            Assert.That(receipt.TargetId, Is.EqualTo(command.OperationId));
            Assert.That(receipt.ResultingRevision, Is.EqualTo(1));
            Assert.That(receipt.OutcomeCode, Is.EqualTo(OutcomeCodes.Ok));
            Assert.That(receipt.RequestHash, Is.EqualTo(CommandFingerprint.Compute(command)));
            Assert.That(Transactions, Is.EqualTo(new[] { (School, true, false) }));
            Assert.That(Commits, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task A_repeated_command_returns_the_saved_answer_and_changes_nothing()
    {
        var command = Create(Guid.NewGuid(), "Subject", "Body");
        var first = await TemplateService.CreateTemplateAsync(command, Administrator, default);
        await TemplateService.UpdateTemplateAsync(
            Update(first.Resource.TemplateId, "Changed", "Changed body", 1),
            Administrator,
            default
        );

        var repeated = await TemplateService.CreateTemplateAsync(command, Administrator, default);

        Assert.Multiple(() =>
        {
            Assert.That(repeated.Replayed, Is.True);
            Assert.That(repeated.Resource, Is.EqualTo(first.Resource), "The answer is the one given the first time.");
            Assert.That(TemplateRows.Single().SubjectTemplate, Is.EqualTo("Changed"));
            Assert.That(ReceiptRows, Has.Count.EqualTo(2));
            Assert.That(Commits, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task An_idempotency_key_is_bound_to_its_actor_command_target_and_request()
    {
        var command = Create(Guid.NewGuid(), "Subject", "Body");
        await TemplateService.CreateTemplateAsync(command, Administrator, default);
        var otherAdministrator = Administrator with { UserId = Guid.NewGuid() };

        Assert.Multiple(() =>
        {
            AssertRule<ConflictException>(
                async () =>
                    await TemplateService.CreateTemplateAsync(
                        command with
                        {
                            BodyTemplate = "Another body",
                        },
                        Administrator,
                        default
                    ),
                ErrorMessages.IdempotencyKeyReused
            );
            AssertRule<ConflictException>(
                async () => await TemplateService.CreateTemplateAsync(command, otherAdministrator, default),
                ErrorMessages.IdempotencyKeyReused
            );
            AssertRule<ConflictException>(
                async () =>
                    await TemplateService.ArchiveTemplateAsync(
                        new()
                        {
                            SchoolId = School,
                            TemplateId = command.OperationId,
                            OperationId = command.OperationId,
                            ExpectedRevision = 1,
                        },
                        Administrator,
                        default
                    ),
                ErrorMessages.IdempotencyKeyReused
            );
            AssertRule<ConflictException>(
                async () =>
                    await TemplateService.UpdateTemplateAsync(
                        new()
                        {
                            SchoolId = School,
                            TemplateId = Guid.NewGuid(),
                            OperationId = command.OperationId,
                            SubjectTemplate = "Subject",
                            BodyTemplate = "Body",
                            ExpectedRevision = 1,
                        },
                        Administrator,
                        default
                    ),
                ErrorMessages.IdempotencyKeyReused
            );
        });
        Assert.That(Commits, Is.EqualTo(1));
    }

    [Test]
    public async Task A_school_has_one_active_template_per_event_and_audience()
    {
        await TemplateService.CreateTemplateAsync(Create(Guid.NewGuid(), "Subject", "Body"), Administrator, default);

        AssertRule<ConflictException>(
            async () =>
                await TemplateService.CreateTemplateAsync(
                    Create(Guid.NewGuid(), "Another", "Body"),
                    Administrator,
                    default
                ),
            ErrorMessages.ActiveTemplateExists
        );
        var forTeachers = await TemplateService.CreateTemplateAsync(
            Create(Guid.NewGuid(), "For teachers", "Body", TemplateAudiences.Teacher),
            Administrator,
            default
        );

        Assert.Multiple(() =>
        {
            Assert.That(forTeachers.Resource.Audience, Is.EqualTo(TemplateAudiences.Teacher));
            Assert.That(TemplateRows, Has.Count.EqualTo(2));
            Assert.That(ReceiptRows, Has.Count.EqualTo(2), "A refused command leaves no receipt.");
        });
    }

    [Test]
    public async Task An_archived_template_makes_room_for_a_new_one()
    {
        var first = await TemplateService.CreateTemplateAsync(
            Create(Guid.NewGuid(), "Subject", "Body"),
            Administrator,
            default
        );

        var archived = await TemplateService.ArchiveTemplateAsync(
            new()
            {
                SchoolId = School,
                TemplateId = first.Resource.TemplateId,
                OperationId = Guid.NewGuid(),
                ExpectedRevision = 1,
            },
            Administrator,
            default
        );
        var second = await TemplateService.CreateTemplateAsync(
            Create(Guid.NewGuid(), "Subject", "Body"),
            Administrator,
            default
        );

        Assert.Multiple(() =>
        {
            Assert.That(archived.Resource.Status, Is.EqualTo(TemplateStatus.Archived));
            Assert.That(archived.Resource.Revision, Is.EqualTo(2));
            Assert.That(second.Resource.Status, Is.EqualTo(TemplateStatus.Active));
            Assert.That(ReceiptRows.Select(x => x.CommandName), Does.Contain(CommandNames.ArchiveTemplate));
        });
    }

    [Test]
    public async Task An_update_needs_the_current_revision_and_an_existing_template()
    {
        var created = await TemplateService.CreateTemplateAsync(
            Create(Guid.NewGuid(), "Subject", "Body"),
            Administrator,
            default
        );
        var templateId = created.Resource.TemplateId;

        AssertRule<ConflictException>(
            async () =>
                await TemplateService.UpdateTemplateAsync(Update(templateId, "New", "Body", 7), Administrator, default),
            ErrorMessages.RevisionConflict
        );
        Assert.ThrowsAsync<NotFoundException>(async () =>
            await TemplateService.UpdateTemplateAsync(Update(Guid.NewGuid(), "New", "Body", 1), Administrator, default)
        );
        var updated = await TemplateService.UpdateTemplateAsync(
            Update(templateId, "New", "New body", 1),
            Administrator,
            default
        );
        var read = await TemplateService.GetTemplateAsync(School, templateId, Administrator, default);

        Assert.Multiple(() =>
        {
            Assert.That(updated.Resource.Revision, Is.EqualTo(2));
            Assert.That(updated.Resource.SubjectTemplate, Is.EqualTo("New"));
            Assert.That(read, Is.EqualTo(updated.Resource));
            Assert.That(ReceiptRows, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public void A_catalogue_that_is_too_large_to_list_is_reported_instead_of_cut_short()
    {
        for (var index = 0; index < 501; index++)
        {
            TemplateRows.Add(
                NotificationTemplate.Create(
                    School,
                    Guid.NewGuid(),
                    NotificationType.LessonScheduled,
                    "Subject",
                    "Body",
                    Start
                )
            );
        }

        AssertRule<ConflictException>(
            async () => await TemplateService.ListTemplatesAsync(School, Administrator, default),
            ErrorMessages.TemplateCatalogueLimit
        );
    }

    [Test]
    public void An_authority_that_ran_out_during_the_command_saves_nothing()
    {
        // The database answers slowly: by the time it has told the time, the check of the actor is too old.
        UnitOfWork
            .Setup(x => x.GetDatabaseTimeAsync(It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                Clock.Advance(TimeSpan.FromSeconds(21));
                return Task.FromResult(Clock.GetUtcNow());
            });
        var actor = Administrator;

        AssertRule<ServiceUnavailableException>(
            async () =>
                await TemplateService.CreateTemplateAsync(Create(Guid.NewGuid(), "Subject", "Body"), actor, default),
            ErrorMessages.AuthorityExpired
        );
        Assert.That(Commits, Is.Zero);
        Assert.That(ReceiptRows, Is.Empty);
    }

    private CreateTemplateCommand Create(Guid operationId, string subject, string body, string? audience = null)
    {
        return new()
        {
            SchoolId = School,
            OperationId = operationId,
            Type = NotificationType.LessonReminder,
            SubjectTemplate = subject,
            BodyTemplate = body,
            Audience = audience,
        };
    }

    private UpdateTemplateCommand Update(Guid templateId, string subject, string body, long expectedRevision)
    {
        return new()
        {
            SchoolId = School,
            TemplateId = templateId,
            OperationId = Guid.NewGuid(),
            SubjectTemplate = subject,
            BodyTemplate = body,
            ExpectedRevision = expectedRevision,
        };
    }
}
