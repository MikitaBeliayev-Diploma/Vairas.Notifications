namespace Vairas.Notifications.Business.Services;

/// <summary>
/// The fingerprint of a command: a hash of what the caller asked for. It is stored with the operation receipt, and a
/// repeated operation ID with another fingerprint is refused. The canonical form (names and order of the fields) is
/// fixed: changing it would make every stored fingerprint differ from a repetition of the same command.
/// </summary>
public static class CommandFingerprint
{
    public static string Compute(CreateTemplateCommand command)
    {
        return Compute(
            CommandNames.CreateTemplate,
            command.OperationId,
            new
            {
                command.Type,
                command.SubjectTemplate,
                command.BodyTemplate,
                command.Audience,
            }
        );
    }

    public static string Compute(UpdateTemplateCommand command)
    {
        return Compute(
            CommandNames.UpdateTemplate,
            command.TemplateId,
            new
            {
                command.SubjectTemplate,
                command.BodyTemplate,
                command.ExpectedRevision,
            }
        );
    }

    public static string Compute(ArchiveTemplateCommand command)
    {
        return Compute(CommandNames.ArchiveTemplate, command.TemplateId, new { command.ExpectedRevision });
    }

    public static string Compute(CancelNotificationCommand command)
    {
        return Compute(
            CommandNames.CancelPendingNotification,
            command.NotificationId,
            new { command.ExpectedRevision }
        );
    }

    private static string Compute(string command, Guid target, object request)
    {
        var canonical = JsonSerializer.Serialize(
            new
            {
                command,
                target,
                request,
            },
            StoredJson.Options
        );
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
