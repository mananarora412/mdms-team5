using MDMS.Application.Configuration;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Messaging;
using MDMS.Worker.Extensions;
using MDMS.Worker.HostedServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MDMS.Tests;

public class M03RabbitMqUnitTests
{
    [Fact]
    public void RabbitMqOptions_DefaultValues_AreValid()
    {
        var options = new RabbitMqOptions();

        var valid = RabbitMqOptions.TryValidate(options, out var error);

        Assert.True(valid);
        Assert.Equal(string.Empty, error);
        Assert.Equal("mdms.commands", options.ExchangeName);
        Assert.Equal("mdms.meter-commands", options.QueueName);
        Assert.Equal("meter.command", options.RoutingKey);
        Assert.Equal((ushort)10, options.PrefetchCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public void RabbitMqOptions_InvalidPort_Fails(int port)
    {
        var options = new RabbitMqOptions { Port = port };

        Assert.False(RabbitMqOptions.TryValidate(options, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void RabbitMqOptions_EmptyHostOrTopology_Fails()
    {
        Assert.False(RabbitMqOptions.TryValidate(new RabbitMqOptions { HostName = "" }, out _));
        Assert.False(RabbitMqOptions.TryValidate(new RabbitMqOptions { ExchangeName = "" }, out _));
        Assert.False(RabbitMqOptions.TryValidate(new RabbitMqOptions { QueueName = "" }, out _));
        Assert.False(RabbitMqOptions.TryValidate(new RabbitMqOptions { RoutingKey = "" }, out _));
        Assert.False(RabbitMqOptions.TryValidate(new RabbitMqOptions { PrefetchCount = 0 }, out _));
    }

    [Fact]
    public void WorkerOptions_DefaultsAndValidation_EnforceSafeBounds()
    {
        var defaults = new WorkerOptions();
        Assert.False(defaults.EnableCommandConsumer);
        Assert.True(WorkerOptions.TryValidate(defaults, out _));

        Assert.False(WorkerOptions.TryValidate(new WorkerOptions { MaxCommandAttempts = 0 }, out _));
        Assert.False(WorkerOptions.TryValidate(new WorkerOptions { StaleClaimTimeoutSeconds = 5 }, out _));
        Assert.False(WorkerOptions.TryValidate(new WorkerOptions { PendingPublishRecoveryIntervalSeconds = 1 }, out _));
        Assert.False(WorkerOptions.TryValidate(new WorkerOptions { ShutdownTimeoutSeconds = 0 }, out _));
    }

    [Fact]
    public void RabbitMqMessageSerializer_RoundTrip_PreservesAllIdentifiers()
    {
        var correlationId = Guid.NewGuid();
        var occurredAtUtc = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
        var original = new MeterCommandMessage(
            MessageId: "cmd-msg-101",
            SchemaVersion: MeterCommandMessage.CurrentSchemaVersion,
            CorrelationId: correlationId,
            CommandId: 42,
            BatchRequestId: 7,
            MeterId: 15,
            CommandType: "PingMeter",
            OccurredAtUtc: occurredAtUtc);

        var bytes = RabbitMqMessageSerializer.Serialize(original);
        var ok = RabbitMqMessageSerializer.TryDeserialize(bytes, out var parsed, out var failureKind, out var error);

        Assert.True(ok, error);
        Assert.Equal(MessageValidationFailureKind.None, failureKind);
        Assert.NotNull(parsed);
        Assert.Equal(original, parsed);
    }

    [Fact]
    public void RabbitMqMessageSerializer_MalformedOrUnsupported_ReturnsExpectedFailureKind()
    {
        Assert.False(RabbitMqMessageSerializer.TryDeserialize(
            ReadOnlyMemory<byte>.Empty,
            out _,
            out var emptyKind,
            out _));
        Assert.Equal(MessageValidationFailureKind.MalformedPayload, emptyKind);

        Assert.False(RabbitMqMessageSerializer.TryDeserialize(
            "{not-valid-json"u8.ToArray(),
            out _,
            out var badJsonKind,
            out _));
        Assert.Equal(MessageValidationFailureKind.MalformedPayload, badJsonKind);

        var unsupportedSchema = new MeterCommandMessage(
            "msg-1",
            SchemaVersion: 99,
            Guid.NewGuid(),
            1,
            1,
            1,
            "PingMeter",
            DateTime.UtcNow);

        Assert.False(RabbitMqMessageSerializer.TryDeserialize(
            RabbitMqMessageSerializer.Serialize(unsupportedSchema),
            out _,
            out var schemaKind,
            out _));
        Assert.Equal(MessageValidationFailureKind.UnsupportedSchemaVersion, schemaKind);

        var missingFields = new MeterCommandMessage(
            "",
            MeterCommandMessage.CurrentSchemaVersion,
            Guid.Empty,
            0,
            1,
            1,
            "PingMeter",
            DateTime.UtcNow);

        Assert.False(RabbitMqMessageSerializer.TryDeserialize(
            RabbitMqMessageSerializer.Serialize(missingFields),
            out _,
            out var missingKind,
            out _));
        Assert.Equal(MessageValidationFailureKind.MissingRequiredFields, missingKind);
    }

    [Fact]
    public async Task BulkCommandPublisher_ThrowsOnInvalidMessage_AndReturnsFalseWhenBrokerUnreachable()
    {
        var options = Options.Create(new RabbitMqOptions
        {
            HostName = "127.0.0.1",
            Port = 59999,
            ConnectRetryAttempts = 1,
            ConnectRetryBaseDelayMs = 50,
            ConnectionTimeoutSeconds = 1,
            PublishTimeoutSeconds = 1
        });

        await using var connectionManager = new RabbitMqConnectionManager(
            options,
            NullLogger<RabbitMqConnectionManager>.Instance,
            "mdms-unit-test");
        var topologyManager = new RabbitMqTopologyManager(
            options,
            NullLogger<RabbitMqTopologyManager>.Instance);
        await using var publisher = new RabbitMqBulkCommandPublisher(
            connectionManager,
            topologyManager,
            options,
            NullLogger<RabbitMqBulkCommandPublisher>.Instance);

        var invalidMessage = new MeterCommandMessage(
            "msg-invalid",
            SchemaVersion: 99,
            Guid.NewGuid(),
            1,
            1,
            1,
            "PingMeter",
            DateTime.UtcNow);

        await Assert.ThrowsAsync<ArgumentException>(() => publisher.PublishAsync(invalidMessage));

        var validMessage = new MeterCommandMessage(
            "msg-valid-unreachable",
            MeterCommandMessage.CurrentSchemaVersion,
            Guid.NewGuid(),
            1,
            1,
            1,
            "PingMeter",
            DateTime.UtcNow);

        var published = await publisher.PublishAsync(validMessage);
        Assert.False(published);
    }

    [Fact]
    public void WorkerAssembly_DoesNotReferenceApi_AndResolvesRequiredInfrastructure()
    {
        var workerAssembly = typeof(MeterCommandConsumerHostedService).Assembly;
        var referencedNames = workerAssembly.GetReferencedAssemblies().Select(a => a.Name).ToList();
        Assert.DoesNotContain("MDMS.API", referencedNames);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=MDMS_DB;Username=postgres;Password=postgres"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(config);
        services.AddMdmsWorkerServices(config);

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<IRabbitMqConnectionManager>());
        Assert.NotNull(provider.GetRequiredService<IRabbitMqTopologyManager>());
        Assert.NotNull(provider.GetRequiredService<IBulkCommandPublisher>());
        Assert.NotNull(provider.GetRequiredService<RabbitMqCommandConsumer>());
        Assert.False(provider.GetRequiredService<IOptions<WorkerOptions>>().Value.EnableCommandConsumer);
        Assert.Contains(
            provider.GetServices<IHostedService>(),
            service => service is MeterCommandConsumerHostedService);
    }

    [Fact]
    public async Task MeterCommandConsumerHostedService_StartsAndStopsSafely_WhenConsumerDisabledOrNoHandlerRegistered()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=MDMS_DB;Username=postgres;Password=postgres",
                ["Worker:EnableCommandConsumer"] = "false"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(config);
        services.AddMdmsWorkerServices(config);

        await using var provider = services.BuildServiceProvider();
        var hostedService = provider.GetServices<IHostedService>()
            .OfType<MeterCommandConsumerHostedService>()
            .Single();

        await hostedService.StartAsync(CancellationToken.None);
        await Task.Delay(50);
        await hostedService.StopAsync(CancellationToken.None);

        var consumer = provider.GetRequiredService<RabbitMqCommandConsumer>();
        Assert.False(consumer.IsRunning);
    }
}
