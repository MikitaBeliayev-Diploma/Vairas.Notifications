namespace Vairas.Notifications.Workers;

/// <summary>
/// Receives the events of Scheduling and Learning Tracking from the broker and hands each to the business layer.
/// A message is completed only after it was applied; one that can never be applied goes to the dead-letter queue,
/// and one that failed for a passing reason is given back to be delivered again.
/// </summary>
public sealed class InboxWorker(
    IServiceScopeFactory scopes,
    IOptions<NotificationBusOptions> options,
    ILogger<InboxWorker> logger
) : BackgroundService
{
    private const int ConcurrentCalls = 4;
    private const int LongestBackOffSeconds = 60;
    private static readonly TimeSpan LockRenewal = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Reads an event from a broker message. The headers of the message must agree with each other and with the
    /// topic the message came from; the body is checked by <see cref="SourceMessagePolicy"/>.
    /// </summary>
    public static SourceMessage Decode(ServiceBusReceivedMessage message, string producer)
    {
        if (
            !Guid.TryParse(ReadProperty(message, IntegrationConstants.EventIdProperty), out var eventId)
            || eventId == Guid.Empty
            || message.MessageId != eventId.ToString("D")
            || ReadProperty(message, IntegrationConstants.ProducerProperty) != producer
            || message.Subject != ReadProperty(message, IntegrationConstants.EventTypeProperty)
            || !int.TryParse(ReadProperty(message, IntegrationConstants.EventVersionProperty), out var eventVersion)
            || !Guid.TryParse(ReadProperty(message, IntegrationConstants.AggregateIdProperty), out var sourceId)
            || !long.TryParse(
                ReadProperty(message, IntegrationConstants.AggregateVersionProperty),
                out var sourceRevision
            )
            || !DateTimeOffset.TryParse(
                ReadProperty(message, IntegrationConstants.OccurredAtProperty),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var occurredAt
            )
            || message.Body.ToMemory().Length > IntegrationConstants.EventBodyMaxBytes
        )
        {
            throw new BadRequestException(ErrorMessages.BrokerEnvelopeNotValid);
        }

        var payload = message.Body.ToString();
        using var json = JsonDocument.Parse(payload);
        if (
            json.RootElement.ValueKind != JsonValueKind.Object
            || !json.RootElement.TryGetProperty(IntegrationConstants.SchoolIdField, out var schoolValue)
            || schoolValue.ValueKind != JsonValueKind.String
            || !schoolValue.TryGetGuid(out var schoolId)
        )
        {
            throw new BadRequestException(ErrorMessages.EventSchoolNotValid);
        }

        var result = new SourceMessage(
            eventId,
            message.Subject,
            eventVersion,
            producer,
            schoolId,
            sourceId,
            sourceRevision,
            occurredAt,
            ReadProperty(message, IntegrationConstants.CorrelationIdProperty),
            payload
        );
        SourceMessagePolicy.ValidateAndHash(result);
        return result;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ReceiveAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(e, "Notifications broker connection deferred");
            }

            try
            {
                await Task.Delay(ReconnectDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private static string ReadProperty(ServiceBusReceivedMessage message, string key)
    {
        return message.ApplicationProperties.TryGetValue(key, out var value)
            ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
            : "";
    }

    /// <summary>Listens to both topics until the service stops or the connection to the broker is lost.</summary>
    private async Task ReceiveAsync(CancellationToken ct)
    {
        var settings = options.Value;
        await using var client = string.IsNullOrWhiteSpace(settings.ConnectionString)
            ? new ServiceBusClient(settings.Namespace, new DefaultAzureCredential())
            : new ServiceBusClient(settings.ConnectionString);
        var processors = new List<ServiceBusProcessor>();
        try
        {
            foreach (
                var (topic, producer) in new[]
                {
                    (settings.SchedulingTopic, SourceProducers.Scheduling),
                    (settings.LearningTopic, SourceProducers.Learning),
                }
            )
            {
                var processor = client.CreateProcessor(
                    topic,
                    settings.Subscription,
                    new()
                    {
                        AutoCompleteMessages = false,
                        MaxConcurrentCalls = ConcurrentCalls,
                        MaxAutoLockRenewalDuration = LockRenewal,
                    }
                );
                processor.ProcessMessageAsync += args => HandleAsync(args, producer);
                processor.ProcessErrorAsync += error =>
                {
                    logger.LogWarning(error.Exception, "Notifications broker unavailable");
                    return Task.CompletedTask;
                };
                processors.Add(processor);
                await processor.StartProcessingAsync(ct);
            }

            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            foreach (var processor in processors)
            {
                await processor.DisposeAsync();
            }
        }
    }

    private async Task HandleAsync(ProcessMessageEventArgs args, string producer)
    {
        var ct = args.CancellationToken;
        try
        {
            var message = Decode(args.Message, producer);
            using var activity = NotificationTelemetry.Activity.StartActivity(TelemetryConstants.ConsumeActivity);
            activity?.AddBaggage(BaggageKeys.CorrelationId, message.CorrelationId);
            using var logScope = logger.BeginScope(
                new Dictionary<string, object>
                {
                    [CorrelationMiddleware.ItemKey] = message.CorrelationId,
                    [TelemetryConstants.EventIdScope] = message.EventId,
                }
            );
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ISourceEventProcessor>().ProcessAsync(message, ct);
            await args.CompleteMessageAsync(args.Message, ct);
            NotificationTelemetry.Events.Add(1);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(
                e,
                "Notification consumption failed; delivery {DeliveryCount}",
                args.Message.DeliveryCount
            );
            await RejectOrDeferAsync(args, e);
        }
    }

    /// <summary>
    /// A message that is wrong in itself will be wrong at every delivery, and so will one that was delivered too
    /// often: both go to the dead-letter queue for a person to look at. Any other failure is taken for a passing
    /// one, and the message is given back after a pause that grows with each delivery.
    /// </summary>
    private async Task RejectOrDeferAsync(ProcessMessageEventArgs args, Exception failure)
    {
        var ct = args.CancellationToken;
        var permanent =
            failure is JsonException or BadRequestException or ConflictException or UnprocessableEntityException;
        if (permanent || args.Message.DeliveryCount >= options.Value.MaxDeliveryCount)
        {
            await args.DeadLetterMessageAsync(
                args.Message,
                IntegrationConstants.EventRejectedReason,
                IntegrationConstants.EventRejectedDescription,
                ct
            );
            NotificationTelemetry.DeadLetters.Add(1);
            return;
        }

        var backOffSeconds = Math.Min(LongestBackOffSeconds, Math.Pow(2, args.Message.DeliveryCount));
        await Task.Delay(TimeSpan.FromSeconds(backOffSeconds), ct);
        await args.AbandonMessageAsync(args.Message, cancellationToken: ct);
        NotificationTelemetry.Deferrals.Add(1);
    }
}
