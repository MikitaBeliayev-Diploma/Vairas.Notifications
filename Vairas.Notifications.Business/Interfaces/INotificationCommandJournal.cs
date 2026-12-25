namespace Vairas.Notifications.Business.Interfaces;

/// <summary>
/// Remembers what every command returned, so that a repeated command gets the same answer and changes nothing.
/// </summary>
public interface INotificationCommandJournal
{
    /// <summary>
    /// The answer the same command saved under the same operation ID, or null when the command is new. An ID that
    /// was used for a different command is refused with <see cref="ConflictException"/>.
    /// </summary>
    Task<MutationDto<TResource>?> FindSavedResultAsync<TResource>(
        NotificationCommandContext command,
        CancellationToken ct
    );

    /// <summary>Adds the receipt of a command that changed a template or a notification.</summary>
    void Record<TResource>(
        NotificationCommandContext command,
        TResource resource,
        long resultingRevision,
        DateTimeOffset now
    );
}
