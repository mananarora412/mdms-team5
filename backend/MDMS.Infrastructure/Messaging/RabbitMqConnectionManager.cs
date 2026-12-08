using MDMS.Application.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace MDMS.Infrastructure.Messaging;

public interface IRabbitMqConnectionManager : IAsyncDisposable, IDisposable
{
    Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken = default);
    Task<IChannel> CreateChannelAsync(CreateChannelOptions? options = null, CancellationToken cancellationToken = default);
}

public sealed class RabbitMqConnectionManager : IRabbitMqConnectionManager
{
    private const int MaxBackoffDelayMs = 10_000;

    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqConnectionManager> _logger;
    private readonly string _clientProvidedName;
    private readonly SemaphoreSlim _connectionLock = new(1, 1);

    private IConnection? _connection;
    private bool _disposed;

    public RabbitMqConnectionManager(
        IOptions<RabbitMqOptions> options,
        ILogger<RabbitMqConnectionManager> logger,
        string? clientProvidedName = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _clientProvidedName = string.IsNullOrWhiteSpace(clientProvidedName)
            ? AppDomain.CurrentDomain.FriendlyName
            : clientProvidedName;
    }

    public async Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_connection is { IsOpen: true })
        {
            return _connection;
        }

        await _connectionLock.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_connection is { IsOpen: true })
            {
                return _connection;
            }

            if (_connection is not null)
            {
                await DisposeConnectionSilentlyAsync(_connection);
                _connection = null;
            }

            var factory = new ConnectionFactory
            {
                HostName = _options.HostName,
                Port = _options.Port,
                VirtualHost = _options.VirtualHost,
                UserName = _options.UserName,
                Password = _options.Password,
                AutomaticRecoveryEnabled = _options.AutomaticRecoveryEnabled,
                TopologyRecoveryEnabled = _options.AutomaticRecoveryEnabled,
                NetworkRecoveryInterval = TimeSpan.FromSeconds(_options.NetworkRecoveryIntervalSeconds),
                RequestedConnectionTimeout = TimeSpan.FromSeconds(_options.ConnectionTimeoutSeconds),
                ClientProvidedName = _clientProvidedName
            };

            Exception? lastException = null;
            var maxAttempts = Math.Max(1, _options.ConnectRetryAttempts);

            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var connection = await factory.CreateConnectionAsync(cancellationToken);
                    AttachConnectionEventHandlers(connection);
                    _connection = connection;

                    _logger.LogInformation(
                        "Connected to RabbitMQ broker at {HostName}:{Port} (VirtualHost={VirtualHost}, Client={ClientName}, Attempt={Attempt}).",
                        _options.HostName,
                        _options.Port,
                        _options.VirtualHost,
                        _clientProvidedName,
                        attempt);

                    return connection;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastException = ex;
                    _logger.LogWarning(
                        ex,
                        "Failed to connect to RabbitMQ broker at {HostName}:{Port} (VirtualHost={VirtualHost}, Attempt={Attempt}/{MaxAttempts}).",
                        _options.HostName,
                        _options.Port,
                        _options.VirtualHost,
                        attempt,
                        maxAttempts);

                    if (attempt < maxAttempts)
                    {
                        var delayMs = ComputeBackoffMs(attempt, _options.ConnectRetryBaseDelayMs);
                        await Task.Delay(delayMs, cancellationToken);
                    }
                }
            }

            throw new InvalidOperationException(
                $"Unable to connect to RabbitMQ broker at {_options.HostName}:{_options.Port} (VirtualHost={_options.VirtualHost}) after {maxAttempts} attempts.",
                lastException);
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    public async Task<IChannel> CreateChannelAsync(
        CreateChannelOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var connection = await GetConnectionAsync(cancellationToken);
        return await connection.CreateChannelAsync(options, cancellationToken);
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await _connectionLock.WaitAsync();
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_connection is not null)
            {
                await DisposeConnectionSilentlyAsync(_connection);
                _connection = null;
            }
        }
        finally
        {
            _connectionLock.Release();
            _connectionLock.Dispose();
        }
    }

    private void AttachConnectionEventHandlers(IConnection connection)
    {
        connection.ConnectionShutdownAsync += (_, args) =>
        {
            _logger.LogWarning(
                "RabbitMQ connection shutdown (Initiator={Initiator}, ReplyCode={ReplyCode}, ReplyText={ReplyText}).",
                args.Initiator,
                args.ReplyCode,
                args.ReplyText);
            return Task.CompletedTask;
        };

        connection.CallbackExceptionAsync += (_, args) =>
        {
            _logger.LogError(
                args.Exception,
                "RabbitMQ connection callback exception occurred.");
            return Task.CompletedTask;
        };

        connection.RecoverySucceededAsync += (_, _) =>
        {
            _logger.LogInformation(
                "RabbitMQ connection recovery succeeded for {HostName}:{Port}.",
                _options.HostName,
                _options.Port);
            return Task.CompletedTask;
        };

        connection.ConnectionRecoveryErrorAsync += (_, args) =>
        {
            _logger.LogError(
                args.Exception,
                "RabbitMQ connection recovery failed for {HostName}:{Port}.",
                _options.HostName,
                _options.Port);
            return Task.CompletedTask;
        };
    }

    private async Task DisposeConnectionSilentlyAsync(IConnection connection)
    {
        try
        {
            if (connection.IsOpen)
            {
                await connection.CloseAsync();
            }

            await connection.DisposeAsync();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Error while disposing closed RabbitMQ connection.");
        }
    }

    private static int ComputeBackoffMs(int attempt, int baseDelayMs)
    {
        var factor = Math.Pow(2, Math.Clamp(attempt - 1, 0, 10));
        var computed = (int)Math.Min(baseDelayMs * factor, MaxBackoffDelayMs);
        return Math.Max(50, computed);
    }
}
