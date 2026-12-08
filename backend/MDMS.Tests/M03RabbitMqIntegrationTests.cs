using System.Collections.Concurrent;
using System.Text;
using MDMS.Application.Configuration;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace MDMS.Tests;

public sealed class M03RabbitMqIntegrationTests : IAsyncLifetime
{
    private readonly string _exchangeName = $"mdms.m03.test.ex.{Guid.NewGuid():N}";
    private readonly string _queueName = $"mdms.m03.test.q.{Guid.NewGuid():N}";
    private readonly string _routingKey = $"test.cmd.{Guid.NewGuid():N}";
    private readonly List<string> _extraQueues = [];
    private readonly List<string> _extraExchanges = [];

    private IOptions<RabbitMqOptions> _options = null!;
    private RabbitMqConnectionManager _connectionManager = null!;
    private RabbitMqTopologyManager _topologyManager = null!;
    private RabbitMqBulkCommandPublisher _publisher = null!;

    public async Task InitializeAsync()
    {
        var host = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
        var port = int.TryParse(Environment.GetEnvironmentVariable("RabbitMq__Port"), out var p) ? p : 5672;
        var vhost = Environment.GetEnvironmentVariable("RabbitMq__VirtualHost") ?? "/";
        var user = Environment.GetEnvironmentVariable("RabbitMq__UserName") ?? "guest";
        var password = Environment.GetEnvironmentVariable("RabbitMq__Password") ?? "guest";

        _options = Options.Create(new RabbitMqOptions
        {
            HostName = host,
            Port = port,
            VirtualHost = vhost,
            UserName = user,
            Password = password,
            ExchangeName = _exchangeName,
            QueueName = _queueName,
            RoutingKey = _routingKey,
            PrefetchCount = 5,
            ConnectRetryAttempts = 3,
            ConnectRetryBaseDelayMs = 200,
            ConnectionTimeoutSeconds = 10,
            PublishTimeoutSeconds = 10
        });

        _connectionManager = new RabbitMqConnectionManager(
            _options,
            NullLogger<RabbitMqConnectionManager>.Instance,
            "mdms-m03-integration-tests");
        _topologyManager = new RabbitMqTopologyManager(
            _options,
            NullLogger<RabbitMqTopologyManager>.Instance);
        _publisher = new RabbitMqBulkCommandPublisher(
            _connectionManager,
            _topologyManager,
            _options,
            NullLogger<RabbitMqBulkCommandPublisher>.Instance);

        await using var channel = await _connectionManager.CreateChannelAsync();
        await _topologyManager.EnsureCommandTopologyAsync(channel);
    }

    public async Task DisposeAsync()
    {
        try
        {
            await using var channel = await _connectionManager.CreateChannelAsync();
            await channel.QueueDeleteAsync(_queueName, ifUnused: false, ifEmpty: false);
            await channel.ExchangeDeleteAsync(_exchangeName, ifUnused: false);

            foreach (var q in _extraQueues)
            {
                await channel.QueueDeleteAsync(q, ifUnused: false, ifEmpty: false);
            }

            foreach (var ex in _extraExchanges)
            {
                await channel.ExchangeDeleteAsync(ex, ifUnused: false);
            }
        }
        catch
        {
            // Best-effort cleanup of test-only resources.
        }

        await _publisher.DisposeAsync();
        await _connectionManager.DisposeAsync();
    }

    [Fact]
    public async Task TopologyDeclaration_IsIdempotent_AndDetectsIncompatibleExistingQueue()
    {
        await using var channel = await _connectionManager.CreateChannelAsync();

        // Repeated declaration with identical settings succeeds.
        await _topologyManager.EnsureCommandTopologyAsync(channel);
        await _topologyManager.EnsureCommandTopologyAsync(channel);

        // Create a durable topic exchange, then verify EnsureTopologyAsync rejects the incompatible Direct type without deleting it.
        var incompatibleExchange = $"mdms.m03.topic.{Guid.NewGuid():N}";
        _extraExchanges.Add(incompatibleExchange);

        await channel.ExchangeDeclareAsync(incompatibleExchange, ExchangeType.Topic, durable: true, autoDelete: false);

        await using var mismatchChannel = await _connectionManager.CreateChannelAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _topologyManager.EnsureTopologyAsync(mismatchChannel, incompatibleExchange, _queueName, _routingKey));
    }

    [Fact]
    public async Task PublishAndConsume_ScopedHandlerProcessesMessage_AndAcknowledgesManually()
    {
        var handler = new RecordingCommandHandler(_ => CommandProcessingOutcome.Succeeded());
        await using var sp = BuildConsumerServices(handler);
        await using var consumer = CreateConsumer(sp);

        await consumer.StartAsync(_exchangeName, _queueName, _routingKey, retryNackDelayOverride: TimeSpan.FromMilliseconds(50));

        var message = NewCommandMessage(commandId: 101, batchRequestId: 11, meterId: 5, "PingMeter");
        var published = await _publisher.PublishToAsync(message, _exchangeName, _routingKey);

        Assert.True(published);
        await handler.WaitForCountAsync(1, TimeSpan.FromSeconds(5));
        await WaitUntilQueueEmptyAsync(_queueName, TimeSpan.FromSeconds(5));

        var recorded = Assert.Single(handler.ReceivedMessages);
        Assert.Equal(message, recorded);
        Assert.Single(handler.ScopeIds);

        await consumer.StopAsync();
    }

    [Fact]
    public async Task PublishToUnboundRoutingKey_DetectsUnroutableMessage_AndReturnsFalse()
    {
        var message = NewCommandMessage(commandId: 202, batchRequestId: 12, meterId: 6, "PingMeter");

        var published = await _publisher.PublishToAsync(
            message,
            _exchangeName,
            routingKey: $"unbound.route.{Guid.NewGuid():N}");

        Assert.False(published);
    }

    [Fact]
    public async Task Consumer_RejectsMalformedAndUnsupportedSchemaMessages_WithoutRequeueLoop()
    {
        var handler = new RecordingCommandHandler(_ => CommandProcessingOutcome.Succeeded());
        await using var sp = BuildConsumerServices(handler);
        await using var consumer = CreateConsumer(sp);

        await consumer.StartAsync(_exchangeName, _queueName, _routingKey, retryNackDelayOverride: TimeSpan.FromMilliseconds(50));

        await using var rawChannel = await _connectionManager.CreateChannelAsync();

        // 1. Malformed JSON
        await rawChannel.BasicPublishAsync(
            _exchangeName,
            _routingKey,
            mandatory: false,
            new BasicProperties { Persistent = true },
            Encoding.UTF8.GetBytes("{invalid-json"));

        // 2. Unsupported SchemaVersion
        var unsupported = NewCommandMessage(303, 13, 7, "PingMeter") with { SchemaVersion = 99 };
        await rawChannel.BasicPublishAsync(
            _exchangeName,
            _routingKey,
            mandatory: false,
            new BasicProperties { Persistent = true },
            RabbitMqMessageSerializer.Serialize(unsupported));

        // 3. Follow with one valid message to prove consumer stays healthy and processed after rejecting invalid ones.
        var valid = NewCommandMessage(304, 13, 8, "RequestLatestReading");
        Assert.True(await _publisher.PublishToAsync(valid, _exchangeName, _routingKey));

        await handler.WaitForCountAsync(1, TimeSpan.FromSeconds(5));
        await WaitUntilQueueEmptyAsync(_queueName, TimeSpan.FromSeconds(5));

        var processed = Assert.Single(handler.ReceivedMessages);
        Assert.Equal(304, processed.CommandId);

        await consumer.StopAsync();
    }

    [Fact]
    public async Task Consumer_HandlesTerminalAndRetryableFailures_WithoutInfiniteRequeueLoop()
    {
        var attempts = 0;
        var handler = new RecordingCommandHandler(msg =>
        {
            if (msg.CommandId == 401)
            {
                return CommandProcessingOutcome.Terminal("Meter permanently retired");
            }

            if (msg.CommandId == 402)
            {
                var attempt = Interlocked.Increment(ref attempts);
                return attempt == 1
                    ? CommandProcessingOutcome.Retryable("Transient timeout")
                    : CommandProcessingOutcome.Succeeded();
            }

            // 403: always returns RetryableFailure; should be requeued once (!Redelivered) and dropped on redelivery.
            return CommandProcessingOutcome.Retryable("Persistent transient error");
        });

        await using var sp = BuildConsumerServices(handler);
        await using var consumer = CreateConsumer(sp);

        await consumer.StartAsync(_exchangeName, _queueName, _routingKey, retryNackDelayOverride: TimeSpan.FromMilliseconds(50));

        Assert.True(await _publisher.PublishToAsync(NewCommandMessage(401, 14, 1, "PingMeter"), _exchangeName, _routingKey));
        Assert.True(await _publisher.PublishToAsync(NewCommandMessage(402, 14, 2, "PingMeter"), _exchangeName, _routingKey));
        Assert.True(await _publisher.PublishToAsync(NewCommandMessage(403, 14, 3, "PingMeter"), _exchangeName, _routingKey));

        // Expected invocations: 401 (1) + 402 (2) + 403 (2: initial + 1 redelivery) = 5 total.
        await handler.WaitForCountAsync(5, TimeSpan.FromSeconds(10));
        await WaitUntilQueueEmptyAsync(_queueName, TimeSpan.FromSeconds(5));

        await Task.Delay(200);
        Assert.Equal(5, handler.ReceivedMessages.Count);

        await consumer.StopAsync();
    }

    [Fact]
    public async Task Consumer_GracefulShutdown_WaitsForInFlightMessageBeforeClosing()
    {
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var handler = new RecordingCommandHandler(async (_, _) =>
        {
            entered.TrySetResult(true);
            await release.Task;
            return CommandProcessingOutcome.Succeeded();
        });

        await using var sp = BuildConsumerServices(handler);
        await using var consumer = CreateConsumer(sp);

        await consumer.StartAsync(_exchangeName, _queueName, _routingKey, retryNackDelayOverride: TimeSpan.FromMilliseconds(50));

        var msg = NewCommandMessage(501, 15, 9, "PingMeter");
        Assert.True(await _publisher.PublishToAsync(msg, _exchangeName, _routingKey));

        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        using var shutdownCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var stopTask = consumer.StopAsync(shutdownCts.Token);

        await Task.Delay(100);
        Assert.False(stopTask.IsCompleted);

        release.TrySetResult(true);
        await stopTask;

        await WaitUntilQueueEmptyAsync(_queueName, TimeSpan.FromSeconds(5));
    }

    private ServiceProvider BuildConsumerServices(RecordingCommandHandler handler)
    {
        var services = new ServiceCollection();
        services.AddScoped<IMeterCommandMessageHandler>(_ => handler);
        return services.BuildServiceProvider();
    }

    private RabbitMqCommandConsumer CreateConsumer(ServiceProvider sp) =>
        new(
            _connectionManager,
            _topologyManager,
            sp.GetRequiredService<IServiceScopeFactory>(),
            _options,
            NullLogger<RabbitMqCommandConsumer>.Instance);

    private static MeterCommandMessage NewCommandMessage(long commandId, long batchRequestId, int meterId, string commandType) =>
        new(
            MessageId: $"test-msg-{commandId}-{Guid.NewGuid():N}",
            SchemaVersion: MeterCommandMessage.CurrentSchemaVersion,
            CorrelationId: Guid.NewGuid(),
            CommandId: commandId,
            BatchRequestId: batchRequestId,
            MeterId: meterId,
            CommandType: commandType,
            OccurredAtUtc: DateTime.UtcNow);

    private async Task WaitUntilQueueEmptyAsync(string queueName, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        await using var channel = await _connectionManager.CreateChannelAsync();
        while (DateTime.UtcNow < deadline)
        {
            var declareOk = await channel.QueueDeclarePassiveAsync(queueName);
            if (declareOk.MessageCount == 0)
            {
                return;
            }

            await Task.Delay(50);
        }

        var finalState = await channel.QueueDeclarePassiveAsync(queueName);
        Assert.Equal(0u, finalState.MessageCount);
    }

    private sealed class RecordingCommandHandler : IMeterCommandMessageHandler
    {
        private readonly Func<MeterCommandMessage, CancellationToken, Task<CommandProcessingOutcome>> _handler;
        private readonly object _waitLock = new();
        private TaskCompletionSource<bool>? _waiter;
        private int _targetCount;

        public RecordingCommandHandler(Func<MeterCommandMessage, CommandProcessingOutcome> syncHandler)
            : this((msg, _) => Task.FromResult(syncHandler(msg)))
        {
        }

        public RecordingCommandHandler(Func<MeterCommandMessage, CancellationToken, Task<CommandProcessingOutcome>> asyncHandler)
        {
            _handler = asyncHandler;
        }

        public ConcurrentQueue<MeterCommandMessage> ReceivedMessages { get; } = new();
        public ConcurrentBag<Guid> ScopeIds { get; } = [];

        public async Task<CommandProcessingOutcome> HandleAsync(MeterCommandMessage message, CancellationToken cancellationToken = default)
        {
            ScopeIds.Add(Guid.NewGuid());
            ReceivedMessages.Enqueue(message);

            lock (_waitLock)
            {
                if (_waiter is not null && ReceivedMessages.Count >= _targetCount)
                {
                    _waiter.TrySetResult(true);
                }
            }

            return await _handler(message, cancellationToken);
        }

        public async Task WaitForCountAsync(int expectedCount, TimeSpan timeout)
        {
            lock (_waitLock)
            {
                if (ReceivedMessages.Count >= expectedCount)
                {
                    return;
                }

                _targetCount = expectedCount;
                _waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            await _waiter.Task.WaitAsync(timeout);
        }
    }
}
