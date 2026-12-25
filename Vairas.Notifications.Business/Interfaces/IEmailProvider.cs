namespace Vairas.Notifications.Business.Interfaces;

public interface IEmailProvider
{
    Task<ProviderAnswer> SubmitAsync(Notification notification, DeliveryAttempt attempt, CancellationToken ct);

    /// <summary>Asks the provider what became of a submission whose outcome is unknown; it never sends.</summary>
    Task<ProviderAnswer> ReconcileAsync(Notification notification, DeliveryAttempt attempt, CancellationToken ct);
}
