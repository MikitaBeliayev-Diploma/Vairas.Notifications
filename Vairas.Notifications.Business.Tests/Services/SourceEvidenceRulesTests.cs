namespace Vairas.Notifications.Business.Tests.Services;

[TestFixture, Category("Unit")]
public sealed class SourceEvidenceRulesTests : BusinessTestBase
{
    [Test]
    public void A_source_must_be_the_one_that_was_asked_for_and_be_complete()
    {
        var sourceId = Guid.NewGuid();
        var lesson = LessonFact(sourceId);
        SourceFact[] broken =
        [
            lesson with
            {
                SchoolId = Guid.NewGuid(),
            },
            lesson with
            {
                SourceId = Guid.NewGuid(),
            },
            lesson with
            {
                Revision = 0,
            },
            lesson with
            {
                Kind = SourceKinds.Assessment,
            },
            lesson with
            {
                EnrollmentIds = [Guid.Empty],
            },
            lesson with
            {
                EnrollmentIds = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToArray(),
            },
            lesson with
            {
                Status = SourceStatuses.Recorded,
            },
            lesson with
            {
                StartsAt = null,
            },
            lesson with
            {
                EndsAt = lesson.StartsAt,
            },
            lesson with
            {
                TeacherId = Guid.Empty,
            },
        ];

        Assert.Multiple(() =>
        {
            Assert.DoesNotThrow(() =>
                SourceEvidenceRules.RequireBoundTo(lesson, School, sourceId, SourceProducers.Scheduling)
            );
            Assert.DoesNotThrow(() =>
                SourceEvidenceRules.RequireBoundTo(AssessmentFact(sourceId), School, sourceId, SourceProducers.Learning)
            );
            foreach (var candidate in broken)
            {
                Assert.Throws<ServiceUnavailableException>(() =>
                    SourceEvidenceRules.RequireBoundTo(candidate, School, sourceId, SourceProducers.Scheduling)
                );
            }
        });
    }

    [Test]
    public void A_scope_must_belong_to_the_school_of_the_source_and_name_each_recipient_once()
    {
        var lesson = LessonFact(Guid.NewGuid());
        var scope = Scope(Student, Teacher);
        RecipientScope[] broken =
        [
            scope with
            {
                SchoolId = Guid.NewGuid(),
            },
            scope with
            {
                SchoolRevision = 0,
            },
            scope with
            {
                UserIds = [Student, Student],
            },
            scope with
            {
                UserIds = [Guid.Empty],
            },
            scope with
            {
                UserIds = [Student, Teacher, Guid.NewGuid()],
            },
            scope with
            {
                SchoolName = " ",
            },
        ];

        Assert.Multiple(() =>
        {
            Assert.DoesNotThrow(() => SourceEvidenceRules.RequireValidScope(lesson, scope, 2, Start));
            foreach (var candidate in broken)
            {
                Assert.Throws<ServiceUnavailableException>(() =>
                    SourceEvidenceRules.RequireValidScope(lesson, candidate, 2, Start)
                );
            }

            AssertRule<ServiceUnavailableException>(
                () => SourceEvidenceRules.RequireValidScope(lesson, scope, 2, Start.AddSeconds(30)),
                ErrorMessages.EvidenceExpired
            );
        });
    }

    [Test]
    public void An_address_must_belong_to_a_named_recipient_and_be_usable()
    {
        var contact = Contact(Student);
        ContactEvidence[] broken =
        [
            contact with
            {
                UserId = Guid.NewGuid(),
            },
            contact with
            {
                Revision = "",
            },
            contact with
            {
                Revision = new string('r', 101),
            },
            contact with
            {
                Address = null,
            },
            contact with
            {
                Address = new string('a', 255),
            },
            contact with
            {
                Address = "student@example.test\r\nBcc: other@example.test",
            },
        ];

        Assert.Multiple(() =>
        {
            Assert.DoesNotThrow(() => SourceEvidenceRules.RequireValidContact(contact, [Student], Start));
            foreach (var candidate in broken)
            {
                Assert.Throws<ServiceUnavailableException>(() =>
                    SourceEvidenceRules.RequireValidContact(candidate, [Student], Start)
                );
            }
        });
    }

    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(31, true)]
    [TestCase(32, false)]
    public void An_answer_of_an_owner_is_used_only_for_about_half_a_minute(int validForSeconds, bool fresh)
    {
        TestDelegate check = () => SourceEvidenceRules.RequireFresh(Start.AddSeconds(validForSeconds), Start);

        if (fresh)
        {
            Assert.DoesNotThrow(check);
        }
        else
        {
            AssertRule<ServiceUnavailableException>(check, ErrorMessages.EvidenceExpired);
        }
    }

    [Test]
    public void The_kind_of_notice_follows_from_the_state_of_the_source()
    {
        var sourceId = Guid.NewGuid();
        var scheduled = LessonFact(sourceId);

        Assert.Multiple(() =>
        {
            Assert.That(
                SourceEvidenceRules.NotificationTypeFor(scheduled, SourceEvents.LessonScheduled),
                Is.EqualTo(NotificationType.LessonScheduled)
            );
            Assert.That(
                SourceEvidenceRules.NotificationTypeFor(scheduled, SourceEvents.LessonRescheduled),
                Is.EqualTo(NotificationType.LessonRescheduled)
            );
            Assert.That(
                SourceEvidenceRules.NotificationTypeFor(
                    LessonFact(sourceId, status: SourceStatuses.Cancelled),
                    SourceEvents.LessonCancelled
                ),
                Is.EqualTo(NotificationType.LessonCancelled)
            );
            Assert.That(
                SourceEvidenceRules.NotificationTypeFor(
                    LessonFact(sourceId, status: SourceStatuses.Completed),
                    SourceEvents.LessonCompleted
                ),
                Is.Null
            );
            Assert.That(
                SourceEvidenceRules.NotificationTypeFor(AssessmentFact(sourceId), SourceEvents.AssessmentPassed),
                Is.EqualTo(NotificationType.AssessmentPassed)
            );
            Assert.That(
                SourceEvidenceRules.NotificationTypeFor(
                    AssessmentFact(sourceId, outcome: AssessmentOutcomes.Failed),
                    SourceEvents.AssessmentFailed
                ),
                Is.EqualTo(NotificationType.AssessmentFailed)
            );
            Assert.That(
                SourceEvidenceRules.NotificationTypeFor(
                    AssessmentFact(sourceId, status: SourceStatuses.Annulled),
                    SourceEvents.AssessmentResultRevised
                ),
                Is.Null
            );
            Assert.Throws<ServiceUnavailableException>(() =>
                SourceEvidenceRules.NotificationTypeFor(
                    AssessmentFact(sourceId, outcome: null),
                    SourceEvents.AssessmentPassed
                )
            );
        });
    }

    [Test]
    public void A_notification_is_still_wanted_only_while_its_source_says_the_same()
    {
        var sourceId = Guid.NewGuid();
        var scheduled = LessonFact(sourceId);
        var cancelled = LessonFact(sourceId, status: SourceStatuses.Cancelled);
        var passed = AssessmentFact(sourceId);
        var failed = AssessmentFact(sourceId, outcome: AssessmentOutcomes.Failed);

        Assert.Multiple(() =>
        {
            Assert.That(SourceEvidenceRules.IsAllowedFor(scheduled, NotificationType.LessonReminder, Start), Is.True);
            Assert.That(SourceEvidenceRules.IsAllowedFor(scheduled, NotificationType.LessonCancelled, Start), Is.False);
            Assert.That(SourceEvidenceRules.IsAllowedFor(cancelled, NotificationType.LessonCancelled, Start), Is.True);
            Assert.That(
                SourceEvidenceRules.IsAllowedFor(scheduled, NotificationType.LessonScheduled, Start.AddDays(3)),
                Is.False,
                "Nobody is told about a lesson that is over."
            );
            Assert.That(SourceEvidenceRules.IsAllowedFor(passed, NotificationType.AssessmentPassed, Start), Is.True);
            Assert.That(SourceEvidenceRules.IsAllowedFor(passed, NotificationType.AssessmentFailed, Start), Is.False);
            Assert.That(SourceEvidenceRules.IsAllowedFor(failed, NotificationType.AssessmentFailed, Start), Is.True);
            Assert.That(
                SourceEvidenceRules.IsAllowedFor(
                    AssessmentFact(sourceId, status: SourceStatuses.ReviewRequired),
                    NotificationType.AssessmentPassed,
                    Start
                ),
                Is.False
            );
            Assert.That(SourceEvidenceRules.IsCurrent(scheduled), Is.True);
            Assert.That(SourceEvidenceRules.IsCurrent(LessonFact(sourceId, status: SourceStatuses.NoShow)), Is.False);
            Assert.That(SourceEvidenceRules.IsCurrent(passed), Is.True);
            Assert.That(
                SourceEvidenceRules.IsCurrent(AssessmentFact(sourceId, status: SourceStatuses.Annulled)),
                Is.False
            );
        });
    }
}
