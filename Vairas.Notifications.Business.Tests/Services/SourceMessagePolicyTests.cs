namespace Vairas.Notifications.Business.Tests.Services;

[TestFixture, Category("Unit")]
public sealed class SourceMessagePolicyTests : BusinessTestBase
{
    [Test]
    public void The_hash_of_a_message_does_not_depend_on_the_order_of_its_fields()
    {
        var sourceId = Guid.NewGuid();
        var message = LessonMessage(sourceId);
        var fields = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(message.Payload)!;
        var reordered = message with { Payload = JsonSerializer.Serialize(fields.Reverse().ToDictionary()) };

        var hash = SourceMessagePolicy.ValidateAndHash(message);

        Assert.Multiple(() =>
        {
            Assert.That(hash, Has.Length.EqualTo(64));
            Assert.That(SourceMessagePolicy.ValidateAndHash(reordered), Is.EqualTo(hash));
            Assert.That(
                SourceMessagePolicy.ValidateAndHash(message with { CorrelationId = "another-request" }),
                Is.Not.EqualTo(hash)
            );
            Assert.That(
                SourceMessagePolicy.ValidateAndHash(message with { OccurredAt = Start.AddSeconds(1) }),
                Is.Not.EqualTo(hash)
            );
        });
    }

    [TestCase(SourceEvents.LessonScheduled)]
    [TestCase(SourceEvents.LessonRescheduled)]
    [TestCase(SourceEvents.LessonCancelled)]
    [TestCase(SourceEvents.LessonCompleted)]
    [TestCase(SourceEvents.LessonNoShow)]
    public void Every_event_of_a_practical_lesson_is_accepted_with_its_own_fields(string eventType)
    {
        Assert.DoesNotThrow(() => SourceMessagePolicy.ValidateAndHash(LessonMessage(Guid.NewGuid(), eventType)));
    }

    [Test]
    public void A_change_of_participants_belongs_to_a_theory_lesson()
    {
        var sourceId = Guid.NewGuid();
        var theory = With(LessonMessage(sourceId, SourceEvents.LessonParticipantsChanged), fields =>
        {
            fields["lessonKind"] = LessonKinds.Theory;
            fields["groupId"] = Guid.NewGuid();
            fields["groupMembershipRevision"] = 2;
            fields.Remove("enrollmentId");
            fields.Remove("vehicleId");
        });
        var practical = With(LessonMessage(sourceId, SourceEvents.LessonParticipantsChanged), fields =>
            fields["groupMembershipRevision"] = 2
        );

        Assert.Multiple(() =>
        {
            Assert.DoesNotThrow(() => SourceMessagePolicy.ValidateAndHash(theory));
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(practical),
                ErrorMessages.EventRosterNotValid
            );
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(With(theory, fields => fields.Remove("groupId"))),
                ErrorMessages.EventFieldNotValid
            );
            AssertRule<BadRequestException>(
                () =>
                    SourceMessagePolicy.ValidateAndHash(With(theory, fields => fields["groupMembershipRevision"] = 0)),
                ErrorMessages.EventNumberNotValid
            );
        });
    }

    [Test]
    public void Results_of_assessments_are_accepted_and_a_revision_names_its_new_status()
    {
        var sourceId = Guid.NewGuid();
        var revised = With(AssessmentMessage(sourceId, SourceEvents.AssessmentResultRevised), fields =>
        {
            fields.Remove("assessedAt");
            fields["version"] = 2;
            fields["status"] = SourceStatuses.Annulled;
        });

        Assert.Multiple(() =>
        {
            Assert.DoesNotThrow(() => SourceMessagePolicy.ValidateAndHash(AssessmentMessage(sourceId)));
            Assert.DoesNotThrow(() =>
                SourceMessagePolicy.ValidateAndHash(AssessmentMessage(sourceId, SourceEvents.AssessmentFailed))
            );
            Assert.DoesNotThrow(() => SourceMessagePolicy.ValidateAndHash(revised));
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(With(revised, fields => fields["status"] = "Lost")),
                ErrorMessages.EventAssessmentStatusNotValid
            );
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(With(revised, fields => fields.Remove("version"))),
                ErrorMessages.EventNumberNotValid
            );
            AssertRule<BadRequestException>(
                () =>
                    SourceMessagePolicy.ValidateAndHash(
                        With(AssessmentMessage(sourceId), fields => fields["assessedAt"] = "yesterday")
                    ),
                ErrorMessages.EventTimeNotValid
            );
        });
    }

    [Test]
    public void An_envelope_that_is_not_valid_is_rejected_before_the_payload_is_read()
    {
        var message = LessonMessage(Guid.NewGuid()) with { Payload = "not json" };
        SourceMessage[] broken =
        [
            message with
            {
                EventId = Guid.Empty,
            },
            message with
            {
                SchoolId = Guid.Empty,
            },
            message with
            {
                SourceId = Guid.Empty,
            },
            message with
            {
                SourceRevision = 0,
            },
            message with
            {
                EventVersion = 2,
            },
            message with
            {
                OccurredAt = default,
            },
            message with
            {
                OccurredAt = new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.FromHours(2)),
            },
            message with
            {
                CorrelationId = "",
            },
            message with
            {
                CorrelationId = "two words",
            },
            message with
            {
                CorrelationId = new string('a', 129),
            },
            message with
            {
                Payload = new string(' ', 65537),
            },
        ];

        Assert.Multiple(() =>
        {
            foreach (var candidate in broken)
            {
                AssertRule<BadRequestException>(
                    () => SourceMessagePolicy.ValidateAndHash(candidate),
                    ErrorMessages.EventEnvelopeNotValid
                );
            }
        });
    }

    [Test]
    public void A_producer_publishes_only_its_own_events()
    {
        var sourceId = Guid.NewGuid();

        Assert.Multiple(() =>
        {
            AssertRule<BadRequestException>(
                () =>
                    SourceMessagePolicy.ValidateAndHash(LessonMessage(sourceId) with { EventType = "LessonInvented" }),
                ErrorMessages.EventNotValid
            );
            AssertRule<BadRequestException>(
                () =>
                    SourceMessagePolicy.ValidateAndHash(
                        LessonMessage(sourceId) with
                        {
                            EventType = SourceEvents.AssessmentPassed,
                        }
                    ),
                ErrorMessages.EventNotValid
            );
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(LessonMessage(sourceId) with { Producer = "billing" }),
                ErrorMessages.EventNotValid
            );
        });
    }

    [Test]
    public void The_payload_must_name_the_school_and_the_source_of_its_envelope()
    {
        var sourceId = Guid.NewGuid();
        var message = LessonMessage(sourceId);

        Assert.Multiple(() =>
        {
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(With(message, fields => fields["schoolId"] = Guid.NewGuid())),
                ErrorMessages.EventBindingMismatch
            );
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(With(message, fields => fields["lessonId"] = Guid.NewGuid())),
                ErrorMessages.EventBindingMismatch
            );
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(With(message, fields => fields.Remove("lessonId"))),
                ErrorMessages.EventBindingMismatch
            );
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(message with { Payload = "[]" }),
                ErrorMessages.EventBindingMismatch
            );
        });
    }

    [Test]
    public void Fields_of_a_lesson_are_checked_one_by_one()
    {
        var message = LessonMessage(Guid.NewGuid());

        Assert.Multiple(() =>
        {
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(With(message, fields => fields["price"] = 10)),
                ErrorMessages.EventFieldUnexpected
            );
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(With(message, fields => fields.Remove("lessonKind"))),
                ErrorMessages.EventFieldNotValid
            );
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(With(message, fields => fields["teacherId"] = Guid.Empty)),
                ErrorMessages.EventFieldNotValid
            );
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ValidateAndHash(With(message, fields => fields["lessonKind"] = "Online")),
                ErrorMessages.EventLessonKindNotValid
            );
            AssertRule<BadRequestException>(
                () =>
                    SourceMessagePolicy.ValidateAndHash(
                        With(message, fields => fields["endsAt"] = "2026-11-26T11:00:00Z")
                    ),
                ErrorMessages.EventIntervalNotValid
            );
            AssertRule<BadRequestException>(
                () =>
                    SourceMessagePolicy.ValidateAndHash(
                        With(message, fields => fields["startsAt"] = "2026-11-26T12:00:00+02:00")
                    ),
                ErrorMessages.EventTimeNotValid
            );
            AssertRule<BadRequestException>(
                () =>
                    SourceMessagePolicy.ValidateAndHash(
                        With(LessonMessage(Guid.NewGuid(), SourceEvents.LessonCompleted), fields =>
                            fields["scheduledDurationMinutes"] = "ninety"
                        )
                    ),
                ErrorMessages.EventNumberNotValid
            );
        });
    }

    [Test]
    public void A_field_that_occurs_twice_is_rejected()
    {
        var message = LessonMessage(Guid.NewGuid());
        var teacherId = Guid.NewGuid();
        var duplicated = message with
        {
            Payload = message.Payload.TrimEnd('}') + $",\"teacherId\":\"{teacherId:D}\"}}",
        };

        AssertRule<BadRequestException>(
            () => SourceMessagePolicy.ValidateAndHash(duplicated),
            ErrorMessages.EventFieldDuplicated
        );
    }

    [Test]
    public void A_producer_and_the_context_of_its_notifications_name_each_other()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                SourceMessagePolicy.ContextOf(SourceProducers.Scheduling),
                Is.EqualTo(SourceContexts.Scheduling)
            );
            Assert.That(
                SourceMessagePolicy.ContextOf(SourceProducers.Learning),
                Is.EqualTo(SourceContexts.LearningTracking)
            );
            Assert.That(
                SourceMessagePolicy.ProducerOf(SourceContexts.Scheduling),
                Is.EqualTo(SourceProducers.Scheduling)
            );
            Assert.That(
                SourceMessagePolicy.ProducerOf(SourceContexts.LearningTracking),
                Is.EqualTo(SourceProducers.Learning)
            );
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ContextOf("billing"),
                ErrorMessages.EventProducerNotValid
            );
            AssertRule<BadRequestException>(
                () => SourceMessagePolicy.ProducerOf("Billing"),
                ErrorMessages.SourceContextNotValid
            );
        });
    }

    /// <summary>The same message with its payload changed.</summary>
    private static SourceMessage With(SourceMessage message, Action<Dictionary<string, object?>> change)
    {
        var fields = JsonSerializer.Deserialize<Dictionary<string, object?>>(message.Payload)!;
        change(fields);
        return message with { Payload = JsonSerializer.Serialize(fields) };
    }
}
