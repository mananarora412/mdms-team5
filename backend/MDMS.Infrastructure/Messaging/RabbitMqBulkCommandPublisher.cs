using MDMS.Application.Configuration;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace MDMS.Infrastructure.Messaging;

public sealed class RabbitMqBulkCommandPublisher : IBulkCommandPublisher, IAsyncDisposable, IDisposable
{
    private readonly IRabbitMqConnectionManager _connectionManager;
    private readonly IRabbitMqTopologyManager _topologyManager;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqBulkCommandPublisher> _logger;
    private readonly SemaphoreSlim _publishLock = new(1, 1);

    private IChannel? _channel;
    private bool _defaultTopologyDeclared;
    private string? _lastUnroutableReason;
    private string? _lastUnroutableMessageId;
    private bool _disposed;

    public RabbitMqBulkCommandPublisher(
        IRabbitMqConnectionManager connectionManager,
        IRabbitMqTopologyManager topologyManager,
        IOptions<RabbitMqOptions> options,
        ILogger<RabbitMqBulkCommandPublisher> logger)
    {
        _connectionManager = connectionManager ?? throw new ArgumentNullException(nameof(connectionManager));
        _topologyManager = topologyManager ?? throw new ArgumentNullException(nameof(topologyManager));
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<bool> PublishAsync(MeterCommandMessage message, CancellationToken cancellationToken = default) =>
        PublishToAsync(
            message,
            _options.ExchangeName,
            _options.RoutingKey,
            ensureDefaultTopology: true,
            cancellationToken);

    public async Task<bool> PublishToAsync(
        MeterCommandMessage message,
        string exchangeName,
        string routingKey,
        bool ensureDefaultTopology = false,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(exchangeName);
        ArgumentException.ThrowIfNullOrWhiteSpace(routingKey);

        if (!RabbitMqMessageSerializer.Validate(message, out var failureKind, out var validationError))
        {
            throw new ArgumentException(
                $"Invalid MeterCommandMessage ({failureKind}): {validationError}",
                nameof(message));
        }

        var body = RabbitMqMessageSerializer.Serialize(message);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.PublishTimeoutSeconds)));
        var publishCt = timeoutCts.Token;

        await _publishLock.WaitAsync(publishCt);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            var channel = await EnsurePublisherChannelAsync(ensureDefaultTopology, publishCt);

            _lastUnroutableMessageId = null;
            _lastUnroutableReason = null;

            var properties = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                ContentEncoding = "utf-8",
                MessageId = message.MessageId,
                CorrelationId = message.CorrelationId.ToString(),
                Type = message.CommandType,
                Timestamp = new AmqpTimestamp(
                    new DateTimeOffset(DateTime.SpecifyKind(message.OccurredAtUtc, DateTimeKind.Utc)).ToUnixTimeSeconds()),
                Headers = new Dictionary<string, object?>
                {
                    ["schemaVersion"] = message.SchemaVersion,
                    ["commandId"] = message.CommandId,
                    ["batchRequestId"] = message.BatchRequestId,
                    ["meterId"] = message.MeterId
                }
            };

            await channel.BasicPublishAsync(
                exchange: exchangeName,
                routingKey: routingKey,
                mandatory: true,
                basicProperties: properties,
                body: body,
                cancellationToken: publishCt);

            if (_lastUnroutableReason is not null &&
                string.Equals(_lastUnroutableMessageId, message.MessageId, StringComparison.Ordinal))
            {
                _logger.LogError(
                    "RabbitMQ returned unroutable command message (MessageId={MessageId}, CommandId={CommandId}, BatchRequestId={BatchRequestId}, CorrelationId={CorrelationId}, Exchange={ExchangeName}, RoutingKey={RoutingKey}, Reason={Reason}).",
                    message.MessageId,
                    message.CommandId,
                    message.BatchRequestId,
                    message.CorrelationId,
                    exchangeName,
                    routingKey,
                    _lastUnroutableReason);
                return false;
            }

            _logger.LogDebug(
                "Published and broker-confirmed MeterCommandMessage (MessageId={MessageId}, CommandId={CommandId}, BatchRequestId={BatchRequestId}, MeterId={MeterId}, CorrelationId={CorrelationId}, Exchange={ExchangeName}, RoutingKey={RoutingKey}).",
                message.MessageId,
                message.CommandId,
                message.BatchRequestId,
                message.MeterId,
                message.CorrelationId,
                exchangeName,
                routingKey);

            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            _logger.LogError(
                ex,
                "RabbitMQ publish timed out after {TimeoutSeconds}s (MessageId={MessageId}, CommandId={CommandId}, CorrelationId={CorrelationId}).",
                _options.PublishTimeoutSeconds,
                message.MessageId,
                message.CommandId,
                message.CorrelationId);
            await ResetChannelAsync();
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to publish MeterCommandMessage to RabbitMQ (MessageId={MessageId}, CommandId={CommandId}, BatchRequestId={BatchRequestId}, CorrelationId={CorrelationId}, Exchange={ExchangeName}, RoutingKey={RoutingKey}).",
                message.MessageId,
                message.CommandId,
                message.BatchRequestId,
                message.CorrelationId,
                exchangeName,
                routingKey);
            await ResetChannelAsync();
            return false;
        }
        finally
        {
            _publishLock.Release();
        }
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await _publishLock.WaitAsync();
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            await ResetChannelAsync();
        }
        finally
        {
            _publishLock.Release();
            _publishLock.Dispose();
        }
    }

    private async Task<IChannel> EnsurePublisherChannelAsync(bool ensureDefaultTopology, CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            if (ensureDefaultTopology && !_defaultTopologyDeclared)
            {
                await _topologyManager.EnsureCommandTopologyAsync(_channel, cancellationToken);
                _defaultTopologyDeclared = true;
            }

            return _channel;
        }

        await ResetChannelAsync();

        var channelOptions = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);

        var channel = await _connectionManager.CreateChannelAsync(channelOptions, cancellationToken);
        channel.BasicReturnAsync += OnBasicReturnAsync;

        if (ensureDefaultTopology)
        {
            await _topologyManager.EnsureCommandTopologyAsync(channel, cancellationToken);
            _defaultTopologyDeclared = true;
        }

        _channel = channel;
        return channel;
    }

    private Task OnBasicReturnAsync(object sender, BasicReturnEventArgs args)
    {
        _lastUnroutableMessageId = args.BasicProperties.MessageId;
        _lastUnroutableReason = $"ReplyCode={args.ReplyCode}, ReplyText={args.ReplyText}, Exchange={args.Exchange}, RoutingKey={args.RoutingKey}";
        return Task.CompletedTask;
    }

    private async Task ResetChannelAsync()
    {
        _defaultTopologyDeclared = false;
        if (_channel is null)
        {
            return;
        }

        try
        {
            _channel.BasicReturnAsync -= OnBasicReturnAsync;
            if (_channel.IsOpen)
            {
                await _channel.CloseAsync();
            }

            await _channel.DisposeAsync();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Error while disposing RabbitMQ publisher channel.");
        }
        finally
        {
            _channel = null;
        }
    }
}
