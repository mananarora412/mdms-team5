using System.Net.Http.Json;
using MDMS.Application.Configuration;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Worker.Realtime;

/// <summary>
/// Worker-side <see cref="IRealtimeNotifier"/> implementation that forwards committed
/// invalidations to <c>MDMS.API</c> over the authenticated internal HTTP bridge.
/// </summary>
public sealed class HttpRealtimeNotifier(
    HttpClient httpClient,
    IOptions<InternalRealtimeOptions> optionsAccessor,
    ILogger<HttpRealtimeNotifier> logger) : IRealtimeNotifier
{
    public const string InvalidateRelativePath = "internal/realtime/invalidate";
    private int _missingKeyWarningLogged;

    public async Task PublishInvalidationAsync(
        RealtimeInvalidationEvent invalidation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invalidation);

        var options = optionsAccessor.Value;
        if (!options.Enabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(options.InternalApiKey))
        {
            if (Interlocked.Exchange(ref _missingKeyWarningLogged, 1) == 0)
            {
                logger.LogWarning(
                    "InternalRealtime:InternalApiKey is not configured; Worker realtime invalidations will be skipped.");
            }
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, InvalidateRelativePath);
        request.Headers.TryAddWithoutValidation(InternalRealtimeOptions.HeaderName, options.InternalApiKey);
        request.Content = JsonContent.Create(invalidation);

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "API realtime bridge rejected invalidation {EventType} ({ScopeType}:{ScopeId}, CorrelationId={CorrelationId}) with HTTP {StatusCode}.",
                    invalidation.EventType,
                    invalidation.ScopeType,
                    invalidation.ScopeId,
                    invalidation.CorrelationId,
                    (int)response.StatusCode);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            logger.LogWarning(
                ex,
                "Timed out posting realtime invalidation {EventType} (CorrelationId={CorrelationId}) to API bridge.",
                invalidation.EventType,
                invalidation.CorrelationId);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(
                ex,
                "API realtime bridge unavailable while posting {EventType} (CorrelationId={CorrelationId}).",
                invalidation.EventType,
                invalidation.CorrelationId);
        }
    }
}
