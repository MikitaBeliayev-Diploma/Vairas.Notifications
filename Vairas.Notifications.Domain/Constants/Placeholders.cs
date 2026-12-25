namespace Vairas.Notifications.Domain.Constants;

/// <summary>The names a template may put in double braces.</summary>
public static class Placeholders
{
    public const string SchoolName = "schoolName";
    public const string AppLink = "appLink";
    public const string StartsAt = "startsAt";
    public const string EndsAt = "endsAt";

    /// <summary>Allowed in every template.</summary>
    public static readonly string[] Common = [SchoolName, AppLink];

    /// <summary>Allowed only where a lesson has a time: scheduled, rescheduled and reminder.</summary>
    public static readonly string[] OfLesson = [StartsAt, EndsAt];
}
