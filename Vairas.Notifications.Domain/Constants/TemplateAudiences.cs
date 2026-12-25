namespace Vairas.Notifications.Domain.Constants;

/// <summary>Who a text is for: every recipient, or only learners or only instructors. The values are stored.</summary>
public static class TemplateAudiences
{
    public const string All = "All";
    public const string Student = "Student";
    public const string Teacher = "Teacher";

    public static readonly string[] Values = [All, Student, Teacher];
}
