using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace MDMS.Infrastructure.Messaging;

public sealed class RabbitMqCommandConsumer : IAsyncDisposable, IDisposable
{
    private static readonly TimeSpan DefaultRetryNackDelay = TimeSpan.FromMilliseconds(500);

    private readonly IRabbitMqConnectionManager _connectionManager;
    private readonly IRabbitMqTopologyManager _topologyManager;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqCommandConsumer> _logger;

    private IChannel? _channel;
    private string? _consumerTag;
    private CancellationTokenSource? _shutdownCts;
    private TimeSpan _retryNackDelay = DefaultRetryNackDelay;
    private int _inFlightCount;
    private TaskCompletionSource<bool> _drainedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _disposed;

    public RabbitMqCommandConsumer(
        IRabbitMqConnectionManager connectionManager,
        IRabbitMqTopologyManager topologyManager,
        IServiceScopeFactory scopeFactory,
        IOptions<RabbitMqOptions> options,
        ILogger<RabbitMqCommandConsumer> logger)
    {
        _connectionManager = connectionManager ?? throw new ArgumentNullException(nameof(connectionManager));
        _topologyManager = topologyManager ?? throw new ArgumentNullException(nameof(topologyManager));
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool IsRunning => _channel is { IsOpen: true } && !string.IsNullOrEmpty(_consumerTag);

    public async Task StartAsync(
        string? exchangeNameOverride = null,
        string? queueNameOverride = null,
        string? routingKeyOverride = null,
        TimeSpan? retryNackDelayOverride = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (IsRunning)
        {
            return;
        }

        var exchangeName = string.IsNullOrWhiteSpace(exchangeNameOverride) ? _options.ExchangeName : exchangeNameOverride;
        var queueName = string.IsNullOrWhiteSpace(queueNameOverride) ? _options.QueueName : queueNameOverride;
        var routingKey = string.IsNullOrWhiteSpace(routingKeyOverride) ? _options.RoutingKey : routingKeyOverride;

        _retryNackDelay = retryNackDelayOverride ?? DefaultRetryNackDelay;
        _shutdownCts = new CancellationTokenSource();
        _drainedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _drainedTcs.TrySetResult(true);

        var channel = await _connectionManager.CreateChannelAsync(options: null, cancellationToken);
        try
        {
            await _topologyManager.EnsureTopologyAsync(channel, exchangeName, queueName, routingKey, cancellationToken);
            await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: _options.PrefetchCount, global: false, cancellationToken: cancellationToken);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += (_, ea) => HandleDeliveryAsync(channel, ea);

            _consumerTag = await channel.BasicConsumeAsync(
                queue: queueName,
                autoAck: false,
                consumer: consumer,
                cancellationToken: cancellationToken);

            _channel = channel;

            _logger.LogInformation(
                "Started RabbitMQ command consumer (Queue={QueueName}, Exchange={ExchangeName}, RoutingKey={RoutingKey}, PrefetchCount={PrefetchCount}, ConsumerTag={ConsumerTag}).",
                queueName,
                exchangeName,
                routingKey,
                _options.PrefetchCount,
                _consumerTag);
        }
        catch
        {
            await channel.DisposeAsync();
            throw;
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (_channel is null)
        {
            return;
        }

        _shutdownCts?.Cancel();

        try
        {
            if (_channel.IsOpen && !string.IsNullOrEmpty(_consumerTag))
            {
                await _channel.BasicCancelAsync(_consumerTag, noWait: false, cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error cancelling RabbitMQ consumer {ConsumerTag} during shutdown.", _consumerTag);
        }

        if (Volatile.Read(ref _inFlightCount) > 0)
        {
            _logger.LogInformation(
                "Waiting for {InFlightCount} in-flight RabbitMQ command message(s) to finish.",
                Volatile.Read(ref _inFlightCount));

            try
            {
                await _drainedTcs.Task.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning(
                    "Shutdown timeout reached with {InFlightCount} in-flight command message(s) still active.",
                    Volatile.Read(ref _inFlightCount));
            }
        }

        try
        {
            if (_channel.IsOpen)
            {
                await _channel.CloseAsync(cancellationToken: CancellationToken.None);
            }

            await _channel.DisposeAsync();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Error disposing RabbitMQ consumer channel during shutdown.");
        }
        finally
        {
            _channel = null;
            _consumerTag = null;
            _shutdownCts?.Dispose();
            _shutdownCts = null;
        }
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await StopAsync(CancellationToken.None);
    }

    private async Task HandleDeliveryAsync(IChannel channel, BasicDeliverEventArgs ea)
    {
        if (Interlocked.Increment(ref _inFlightCount) == 1)
        {
            _drainedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        try
        {
            var shutdownToken = _shutdownCts?.Token ?? CancellationToken.None;

            if (!RabbitMqMessageSerializer.TryDeserialize(
                    ea.Body,
                    out var message,
                    out var failureKind,
                    out var validationError))
            {
                _logger.LogWarning(
                    "Rejecting invalid RabbitMQ command message without requeue (DeliveryTag={DeliveryTag}, MessageId={MessageId}, CorrelationId={CorrelationId}, FailureKind={FailureKind}, Error={Error}).",
                    ea.DeliveryTag,
                    ea.BasicProperties.MessageId,
                    ea.BasicProperties.CorrelationId,
                    failureKind,
                    validationError);

                await SafeRejectAsync(channel, ea.DeliveryTag, requeue: false);
                return;
            }

            using var logScope = _logger.BeginScope(new Dictionary<string, object?>
            {
                ["MessageId"] = message!.MessageId,
                ["CommandId"] = message.CommandId,
                ["BatchRequestId"] = message.BatchRequestId,
                ["MeterId"] = message.MeterId,
                ["CorrelationId"] = message.CorrelationId,
                ["DeliveryTag"] = ea.DeliveryTag
            });

            CommandProcessingOutcome outcome;
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var handler = scope.ServiceProvider.GetService<IMeterCommandMessageHandler>();
                if (handler is null)
                {
                    _logger.LogCritical(
                        "No IMeterCommandMessageHandler is registered. Requeuing command message without acknowledgment (CommandId={CommandId}, MessageId={MessageId}).",
                        message.CommandId,
                        message.MessageId);
                    await DelayForRetryAsync(shutdownToken);
                    await SafeNackAsync(channel, ea.DeliveryTag, requeue: true);
                    return;
                }

                outcome = await handler.HandleAsync(message, shutdownToken);
            }
            catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
            {
                _logger.LogWarning(
                    "Command processing cancelled due to Worker shutdown; requeuing message (CommandId={CommandId}, MessageId={MessageId}).",
                    message.CommandId,
                    message.MessageId);
                await SafeNackAsync(channel, ea.DeliveryTag, requeue: true);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Unhandled exception while processing command message (CommandId={CommandId}, MessageId={MessageId}, Redelivered={Redelivered}).",
                    message.CommandId,
                    message.MessageId,
                    ea.Redelivered);
                outcome = CommandProcessingOutcome.Retryable($"Unhandled exception: {ex.Message}");
            }

            switch (outcome.Status)
            {
                case CommandProcessingStatus.Succeeded:
                    await SafeAckAsync(channel, ea.DeliveryTag);
                    _logger.LogInformation(
                        "Acknowledged command message (CommandId={CommandId}, MessageId={MessageId}, CorrelationId={CorrelationId}).",
                        message.CommandId,
                        message.MessageId,
                        message.CorrelationId);
                    break;

                case CommandProcessingStatus.TerminalFailure:
                    _logger.LogWarning(
                        "Command message failed terminally and will not be requeued (CommandId={CommandId}, MessageId={MessageId}, Reason={Reason}).",
                        message.CommandId,
                        message.MessageId,
                        outcome.Reason);
                    await SafeNackAsync(channel, ea.DeliveryTag, requeue: false);
                    break;

                case CommandProcessingStatus.RetryableFailure:
                    await DelayForRetryAsync(shutdownToken);

                    // Prevent uncontrolled infinite requeue loops: requeue once on initial delivery;
                    // if already redelivered and still failing, drop from broker and rely on DB-backed M04 recovery.
                    var shouldRequeue = !ea.Redelivered && !shutdownToken.IsCancellationRequested;
                    _logger.LogWarning(
                        "Command message failed with retryable error (CommandId={CommandId}, MessageId={MessageId}, Redelivered={Redelivered}, Requeue={Requeue}, Reason={Reason}).",
                        message.CommandId,
                        message.MessageId,
                        ea.Redelivered,
                        shouldRequeue,
                        outcome.Reason);

                    await SafeNackAsync(channel, ea.DeliveryTag, requeue: shouldRequeue);
                    break;
            }
        }
        finally
        {
            if (Interlocked.Decrement(ref _inFlightCount) == 0)
            {
                _drainedTcs.TrySetResult(true);
            }
        }
    }

    private async Task DelayForRetryAsync(CancellationToken cancellationToken)
    {
        if (_retryNackDelay <= TimeSpan.Zero || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        try
        {
            await Task.Delay(_retryNackDelay, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Proceed to nack during shutdown.
        }
    }

    private async Task SafeAckAsync(IChannel channel, ulong deliveryTag)
    {
        if (!channel.IsOpen)
        {
            return;
        }

        try
        {
            await channel.BasicAckAsync(deliveryTag, multiple: false, cancellationToken: CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to ACK RabbitMQ delivery {DeliveryTag}.", deliveryTag);
        }
    }

    private async Task SafeNackAsync(IChannel channel, ulong deliveryTag, bool requeue)
    {
        if (!channel.IsOpen)
        {
            return;
        }

        try
        {
            await channel.BasicNackAsync(deliveryTag, multiple: false, requeue: requeue, cancellationToken: CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to NACK RabbitMQ delivery {DeliveryTag} (Requeue={Requeue}).", deliveryTag, requeue);
        }
    }

    private async Task SafeRejectAsync(IChannel channel, ulong deliveryTag, bool requeue)
    {
        if (!channel.IsOpen)
        {
            return;
        }

        try
        {
            await channel.BasicRejectAsync(deliveryTag, requeue: requeue, cancellationToken: CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to REJECT RabbitMQ delivery {DeliveryTag} (Requeue={Requeue}).", deliveryTag, requeue);
        }
    }
}
