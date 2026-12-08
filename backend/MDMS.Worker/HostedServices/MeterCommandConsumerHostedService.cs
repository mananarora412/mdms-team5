using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Worker.HostedServices;

/// <summary>
/// Hosts the RabbitMQ bulk meter command consumer with explicit production safety gating until M04.
/// </summary>
public sealed class MeterCommandConsumerHostedService(
    RabbitMqCommandConsumer consumer,
    IServiceScopeFactory scopeFactory,
    IOptions<WorkerOptions> workerOptions,
    IOptions<RabbitMqOptions> rabbitMqOptions,
    ILogger<MeterCommandConsumerHostedService> logger) : BackgroundService
{
    private readonly WorkerOptions _workerOptions = workerOptions.Value;
    private readonly RabbitMqOptions _rabbitMqOptions = rabbitMqOptions.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_workerOptions.EnableCommandConsumer)
        {
            logger.LogInformation(
                "Production meter command consumer is disabled (Worker:EnableCommandConsumer=false). Queue '{QueueName}' will not be consumed until M04 enables a command handler.",
                _rabbitMqOptions.QueueName);
            return;
        }

        using (var scope = scopeFactory.CreateScope())
        {
            var handler = scope.ServiceProvider.GetService<IMeterCommandMessageHandler>();
            if (handler is null)
            {
                logger.LogCritical(
                    "Worker:EnableCommandConsumer is true, but no IMeterCommandMessageHandler is registered. Refusing to start RabbitMQ command consumer for queue '{QueueName}'.",
                    _rabbitMqOptions.QueueName);
                return;
            }
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await consumer.StartAsync(
                    retryNackDelayOverride: TimeSpan.FromMilliseconds(_workerOptions.CommandRetryDelayMs),
                    cancellationToken: stoppingToken);
                await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Failed to start or maintain RabbitMQ command consumer for queue '{QueueName}'. Retrying in 10 seconds.",
                    _rabbitMqOptions.QueueName);

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("Stopping MeterCommandConsumerHostedService...");
        await consumer.StopAsync(cancellationToken);
        await base.StopAsync(cancellationToken);
    }
}
