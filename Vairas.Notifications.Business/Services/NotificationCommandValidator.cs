namespace Vairas.Notifications.Business.Services;

/// <summary>Checks of command arguments that do not need the database.</summary>
public static class NotificationCommandValidator
{
    public static void RequireId(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new BadRequestException();
        }
    }

    /// <summary>
    /// Admits a command of an administrator: the IDs must be given and the actor must administer the school. The
    /// order of the checks decides which error the client sees.
    /// </summary>
    public static NotificationCommandContext AdmitAdministrator(
        Guid schoolId,
        Guid operationId,
        Guid targetId,
        NotificationActor actor,
        string commandName,
        string fingerprint
    )
    {
        RequireId(targetId);
        RequireId(operationId);
        RequireId(schoolId);
        actor.RequireAdministratorOf(schoolId);
        return new(schoolId, operationId, targetId, actor, commandName, fingerprint);
    }
}
