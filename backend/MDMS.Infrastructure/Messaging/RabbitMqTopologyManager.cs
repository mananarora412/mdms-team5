using MDMS.Application.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace MDMS.Infrastructure.Messaging;

public interface IRabbitMqTopologyManager
{
    Task EnsureCommandTopologyAsync(IChannel channel, CancellationToken cancellationToken = default);

    Task EnsureTopologyAsync(
        IChannel channel,
        string exchangeName,
        string queueName,
        string routingKey,
        CancellationToken cancellationToken = default);
}

public sealed class RabbitMqTopologyManager(
    IOptions<RabbitMqOptions> options,
    ILogger<RabbitMqTopologyManager> logger) : IRabbitMqTopologyManager
{
    private readonly RabbitMqOptions _options = options.Value;

    public Task EnsureCommandTopologyAsync(IChannel channel, CancellationToken cancellationToken = default) =>
        EnsureTopologyAsync(
            channel,
            _options.ExchangeName,
            _options.QueueName,
            _options.RoutingKey,
            cancellationToken);

    public async Task EnsureTopologyAsync(
        IChannel channel,
        string exchangeName,
        string queueName,
        string routingKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentException.ThrowIfNullOrWhiteSpace(exchangeName);
        ArgumentException.ThrowIfNullOrWhiteSpace(queueName);
        ArgumentException.ThrowIfNullOrWhiteSpace(routingKey);

        try
        {
            await channel.ExchangeDeclareAsync(
                exchange: exchangeName,
                type: ExchangeType.Direct,
                durable: true,
                autoDelete: false,
                arguments: null,
                cancellationToken: cancellationToken);

            await channel.QueueDeclareAsync(
                queue: queueName,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null,
                cancellationToken: cancellationToken);

            await channel.QueueBindAsync(
                queue: queueName,
                exchange: exchangeName,
                routingKey: routingKey,
                arguments: null,
                cancellationToken: cancellationToken);

            logger.LogDebug(
                "Declared RabbitMQ topology: Exchange={ExchangeName} (direct, durable), Queue={QueueName} (durable), RoutingKey={RoutingKey}.",
                exchangeName,
                queueName,
                routingKey);
        }
        catch (OperationInterruptedException ex)
        {
            logger.LogError(
                ex,
                "RabbitMQ topology declaration failed due to an incompatible existing exchange or queue configuration (Exchange={ExchangeName}, Queue={QueueName}, RoutingKey={RoutingKey}). Existing resources will NOT be automatically deleted.",
                exchangeName,
                queueName,
                routingKey);

            throw new InvalidOperationException(
                $"Incompatible existing RabbitMQ topology detected for exchange '{exchangeName}' or queue '{queueName}'. Manual inspection is required; automatic deletion is disabled.",
                ex);
        }
    }
}
