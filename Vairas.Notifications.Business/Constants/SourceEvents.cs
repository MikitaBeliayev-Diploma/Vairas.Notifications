namespace Vairas.Notifications.Business.Constants;

/// <summary>The event types of Scheduling and Learning Tracking the service listens to.</summary>
public static class SourceEvents
{
    public const string LessonScheduled = "LessonScheduled";
    public const string LessonRescheduled = "LessonRescheduled";
    public const string LessonCancelled = "LessonCancelled";
    public const string LessonCompleted = "LessonCompleted";
    public const string LessonNoShow = "LessonNoShow";
    public const string LessonParticipantsChanged = "LessonParticipantsChanged";
    public const string AssessmentPassed = "AssessmentPassed";
    public const string AssessmentFailed = "AssessmentFailed";
    public const string AssessmentResultRevised = "AssessmentResultRevised";

    public static readonly string[] OfScheduling =
    [
        LessonScheduled,
        LessonRescheduled,
        LessonCancelled,
        LessonCompleted,
        LessonNoShow,
        LessonParticipantsChanged,
    ];

    public static readonly string[] OfLearning = [AssessmentPassed, AssessmentFailed, AssessmentResultRevised];
}
