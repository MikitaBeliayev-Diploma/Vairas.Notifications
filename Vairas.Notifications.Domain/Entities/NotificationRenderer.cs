namespace Vairas.Notifications.Domain.Entities;

/// <summary>Allowlisted text substitution. Values are encoded once and never evaluated as template code.</summary>
public static partial class NotificationRenderer
{
    private const string OpeningBraces = "{{";
    private const string ClosingBraces = "}}";

    [GeneratedRegex(@"\{\{([A-Za-z][A-Za-z0-9]*)\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex Token();

    /// <summary>
    /// Refuses a subject or a body that is empty, too long or contains control characters, a placeholder the type of
    /// notification does not support, or braces that are not a placeholder.
    /// </summary>
    public static void Validate(NotificationType type, string subject, string body)
    {
        if (
            !Enum.IsDefined(type)
            || string.IsNullOrWhiteSpace(subject)
            || subject.Length > NotificationTemplateMetadata.SubjectMaxLength
            || subject.Any(char.IsControl)
            || string.IsNullOrWhiteSpace(body)
            || body.Length > NotificationTemplateMetadata.BodyMaxLength
            || body.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'))
        )
        {
            throw new BadRequestException(ErrorMessages.TemplateNotValid);
        }

        foreach (var text in new[] { subject, body })
        {
            foreach (Match token in Token().Matches(text))
            {
                if (!IsAllowed(type, token.Groups[1].Value))
                {
                    throw new BadRequestException(ErrorMessages.PlaceholderUnknown);
                }
            }

            var remainder = Token().Replace(text, "");
            if (
                remainder.Contains(OpeningBraces, StringComparison.Ordinal)
                || remainder.Contains(ClosingBraces, StringComparison.Ordinal)
            )
            {
                throw new BadRequestException(ErrorMessages.TemplateNotValid);
            }
        }
    }

    /// <summary>
    /// Puts the values into the subject and the body. A value is HTML-encoded and is never read as a placeholder
    /// again. A missing or unsafe value is refused: the text cannot be sent as it is.
    /// </summary>
    public static NotificationContent Render(
        NotificationType type,
        string subject,
        string body,
        IReadOnlyDictionary<string, string> values
    )
    {
        Validate(type, subject, body);

        string Replace(Match token)
        {
            var key = token.Groups[1].Value;
            if (!values.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
            {
                throw new UnprocessableEntityException(ErrorMessages.PlaceholderMissing);
            }

            if (value.Any(char.IsControl))
            {
                throw new UnprocessableEntityException(ErrorMessages.PlaceholderValueNotValid);
            }

            if (key == Placeholders.AppLink && !IsSafeLink(value))
            {
                throw new UnprocessableEntityException(ErrorMessages.AppLinkNotValid);
            }

            return WebUtility.HtmlEncode(value);
        }

        var rendered = new NotificationContent(Token().Replace(subject, Replace), Token().Replace(body, Replace));
        if (
            rendered.Subject.Length > NotificationTemplateMetadata.SubjectMaxLength
            || rendered.Body.Length > NotificationTemplateMetadata.BodyMaxLength
        )
        {
            throw new UnprocessableEntityException(ErrorMessages.ContentTooLong);
        }

        return rendered;
    }

    private static bool IsSafeLink(string value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.UserInfo.Length == 0;
    }

    private static bool IsAllowed(NotificationType type, string key)
    {
        return Placeholders.Common.Contains(key, StringComparer.Ordinal)
            || type
                is NotificationType.LessonScheduled
                    or NotificationType.LessonRescheduled
                    or NotificationType.LessonReminder
                && Placeholders.OfLesson.Contains(key, StringComparer.Ordinal);
    }
}
