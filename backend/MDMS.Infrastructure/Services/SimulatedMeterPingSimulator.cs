using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Services;

public sealed class SimulatedMeterPingSimulator(IOptions<BulkCommandOptions> options) : IMeterPingSimulator
{
    private readonly BulkCommandOptions _options = options.Value;

    public Task<PingSimulationResult> PingAsync(
        int meterId,
        string meterNumber,
        string meterStatus,
        int attemptNumber,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!string.Equals(meterStatus, "Active", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(new PingSimulationResult(
                Reachable: false,
                LatencyMs: 0,
                IsTransientFailure: false,
                FailureReason: $"Meter '{meterNumber}' is not active (Status={meterStatus})."));
        }

        if (_options.SimulatedUnreachableMeterIds is { Length: > 0 } &&
            _options.SimulatedUnreachableMeterIds.Contains(meterId))
        {
            return Task.FromResult(new PingSimulationResult(
                Reachable: false,
                LatencyMs: 0,
                IsTransientFailure: false,
                FailureReason: $"Simulated gateway timeout: meter '{meterNumber}' is unreachable."));
        }

        var min = Math.Max(0, _options.SimulatedPingLatencyMinMs);
        var max = Math.Max(min, _options.SimulatedPingLatencyMaxMs);
        var span = max - min + 1;
        var latencyMs = min + (Math.Abs(meterId + attemptNumber) % span);

        return Task.FromResult(new PingSimulationResult(
            Reachable: true,
            LatencyMs: latencyMs,
            IsTransientFailure: false));
    }
}
