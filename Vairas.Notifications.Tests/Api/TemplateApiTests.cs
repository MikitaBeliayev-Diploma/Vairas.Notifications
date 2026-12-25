namespace Vairas.Notifications.Tests.Api;

/// <summary>The notification templates of a school: their life, repeated commands and the wording per audience.</summary>
[TestFixture, Category("Integration"), NonParallelizable]
public sealed class TemplateApiTests : IntegrationTestBase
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
    public async Task Template_lifecycle_persists_and_original_create_replays_after_updates_and_archive()
    {
        var operation = Guid.NewGuid();
        CommandResponse<TemplateResponse> original;
        using (var created = await CreateTemplate(Create, operation))
        {
            Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            original = (await created.Content.ReadFromJsonAsync<CommandResponse<TemplateResponse>>(Json))!;
            Assert.That(
                created.Headers.Location!.ToString(),
                Does.EndWith($"/notification-templates/{original.Resource.TemplateId}")
            );
        }

        Assert.That(original.Resource.Type, Is.EqualTo(NotificationType.LessonScheduled));
        var updated = await Read<CommandResponse<TemplateResponse>>(
            UpdateTemplate(original.Resource.TemplateId, new("Changed", "Changed body", 1))
        );
        Assert.That(updated.Resource.Revision, Is.EqualTo(2));
        await Expect(HttpStatusCode.OK, ArchiveTemplate(operation, 2));
        var replayed = await Read<CommandResponse<TemplateResponse>>(CreateTemplate(Create, operation));
        Assert.That(replayed.Resource, Is.EqualTo(original.Resource));
        Assert.That(replayed.Replayed, Is.True);
        var current = await Read<TemplateResponse>(Send(HttpMethod.Get, $"{Templates}/{operation}"));
        Assert.That(current.Status, Is.EqualTo(TemplateStatus.Archived));
        Assert.That((await Read<TemplateResponse[]>(Send(HttpMethod.Get, Templates))).Length, Is.EqualTo(1));
        // Archival permits a new active template of this type.
        await Expect(HttpStatusCode.Created, CreateTemplate(Create));
    }

    [Test]
    public async Task Duplicate_active_template_and_stale_revision_roll_back_receipts()
    {
        var operation = Guid.NewGuid();
        await Expect(HttpStatusCode.Created, CreateTemplate(Create, operation));
        var duplicateOperation = Guid.NewGuid();
        await Problem(
            CreateTemplate(Create, duplicateOperation),
            409,
            "RESOURCE_CONFLICT",
            ErrorMessages.ActiveTemplateExists
        );
        await Problem(
            UpdateTemplate(operation, new("changed", "body", 9)),
            409,
            "RESOURCE_CONFLICT",
            ErrorMessages.RevisionConflict
        );
        await using var db = Env.Database.OwnerDb();
        Assert.That(await db.OperationReceipts.AnyAsync(x => x.OperationId == duplicateOperation), Is.False);
        Assert.That(await db.OperationReceipts.CountAsync(x => x.SchoolId == Env.School), Is.EqualTo(1));
        Assert.That(
            (await db.NotificationTemplates.SingleAsync(x => x.TemplateId == operation)).Revision,
            Is.EqualTo(1)
        );
    }

    [Test]
    public async Task Operation_reuse_with_changed_payload_command_or_actor_is_rejected()
    {
        var operation = Guid.NewGuid();
        await Expect(HttpStatusCode.Created, CreateTemplate(Create, operation));
        await Problem(
            CreateTemplate(Create with { SubjectTemplate = "Changed" }, operation),
            409,
            "RESOURCE_CONFLICT",
            ErrorMessages.IdempotencyKeyReused
        );
        await Problem(
            ArchiveTemplate(operation, 1, operation),
            409,
            "RESOURCE_CONFLICT",
            ErrorMessages.IdempotencyKeyReused
        );
        // The same token now belongs to another user profile.
        Env.Dependencies.Users[Env.Identity] = Guid.NewGuid();
        await Problem(CreateTemplate(Create, operation), 409, "RESOURCE_CONFLICT", ErrorMessages.IdempotencyKeyReused);
    }

    [Test]
    public async Task Concurrent_same_operation_creates_one_template_and_one_replay()
    {
        var operation = Guid.NewGuid();
        var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => CreateTemplate(Create, operation)));
        try
        {
            Assert.That(responses.Select(x => (int)x.StatusCode).Order(), Is.EqualTo(new[] { 200, 201 }));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Test]
    public async Task A_school_keeps_one_text_per_event_and_audience_and_the_recipient_gets_the_closest_one()
    {
        // AC-027: learners and instructors may be worded differently; a text for everybody is the fallback.
        var type = NotificationType.AssessmentFailed;
        var all = await Read<CommandResponse<TemplateResponse>>(
            CreateTemplate(new(type, "For everybody", "{{schoolName}} {{appLink}}")),
            HttpStatusCode.Created
        );
        Assert.That(all.Resource.Audience, Is.EqualTo("All"));
        var teacher = await Read<CommandResponse<TemplateResponse>>(
            CreateTemplate(new(type, "For instructors", "{{schoolName}} {{appLink}}", "Teacher")),
            HttpStatusCode.Created
        );
        Assert.That(teacher.Resource.Audience, Is.EqualTo("Teacher"));
        await Expect(
            HttpStatusCode.Conflict,
            CreateTemplate(new(type, "Second", "{{schoolName}} {{appLink}}", "Teacher"))
        );
        await Expect(
            HttpStatusCode.BadRequest,
            CreateTemplate(new(type, "Nobody", "{{schoolName}} {{appLink}}", "Parents"))
        );
        var stored = (await Read<TemplateResponse[]>(Send(HttpMethod.Get, Templates)))
            .Where(x => x.Type == type && x.Status == TemplateStatus.Active)
            .Select(x =>
                NotificationTemplate.Create(
                    Env.School,
                    x.TemplateId,
                    x.Type,
                    x.SubjectTemplate,
                    x.BodyTemplate,
                    x.CreatedAt,
                    x.Audience
                )
            )
            .ToArray();
        Assert.That(NotificationTemplate.For(stored, type, true)!.SubjectTemplate, Is.EqualTo("For instructors"));
        Assert.That(NotificationTemplate.For(stored, type, false)!.SubjectTemplate, Is.EqualTo("For everybody"));
        Assert.That(NotificationTemplate.For(stored, NotificationType.LessonReminder, false), Is.Null);
    }
}
