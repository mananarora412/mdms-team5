using System.Security.Cryptography;
using System.Text;
using MDMS.Application.Configuration;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;

namespace MDMS.API.Controllers;

/// <summary>
/// Internal Worker-to-API bridge endpoint for forwarding committed Worker invalidations to SignalR.
/// Authenticated exclusively via <c>X-MDMS-Internal-Key</c>; ordinary JWT Bearer tokens are not accepted.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("internal/realtime")]
[Produces("application/json")]
public sealed class InternalRealtimeController(
    IRealtimeNotifier realtimeNotifier,
    IOptions<InternalRealtimeOptions> internalRealtimeOptions,
    ILogger<InternalRealtimeController> logger) : ControllerBase
{
    [HttpPost("invalidate")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Invalidate(
        [FromBody] RealtimeInvalidationEvent invalidation,
        CancellationToken cancellationToken)
    {
        if (!IsAuthorizedInternalRequest(internalRealtimeOptions.Value.InternalApiKey))
        {
            logger.LogWarning(
                "Rejected internal realtime invalidation request due to missing or invalid internal key (TraceId={TraceId}).",
                HttpContext.TraceIdentifier);

            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Internal authentication failed.",
                detail: "A valid X-MDMS-Internal-Key header is required.",
                instance: HttpContext.Request.Path,
                extensions: new Dictionary<string, object?>
                {
                    ["errorCode"] = "internal_unauthorized"
                });
        }

        var validationErrors = ValidatePayload(invalidation);
        if (validationErrors.ErrorCount > 0)
        {
            return ValidationProblem(validationErrors);
        }

        await realtimeNotifier.PublishInvalidationAsync(invalidation, cancellationToken);
        return Accepted();
    }

    private bool IsAuthorizedInternalRequest(string configuredKey)
    {
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            return false;
        }

        if (!Request.Headers.TryGetValue(InternalRealtimeOptions.HeaderName, out var providedValues) ||
            providedValues.Count != 1)
        {
            return false;
        }

        var providedKey = providedValues[0];
        if (string.IsNullOrWhiteSpace(providedKey))
        {
            return false;
        }

        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(configuredKey));
        var actualHash = SHA256.HashData(Encoding.UTF8.GetBytes(providedKey));
        return CryptographicOperations.FixedTimeEquals(expectedHash, actualHash);
    }

    private static ModelStateDictionary ValidatePayload(RealtimeInvalidationEvent invalidation)
    {
        var modelState = new ModelStateDictionary();

        if (string.IsNullOrWhiteSpace(invalidation.EventType) ||
            !RealtimeConstants.EventTypes.All.Contains(invalidation.EventType))
        {
            modelState.AddModelError(
                nameof(RealtimeInvalidationEvent.EventType),
                $"EventType '{invalidation.EventType}' is not supported.");
        }

        if (string.IsNullOrWhiteSpace(invalidation.ScopeType) ||
            !RealtimeConstants.Scopes.All.Contains(invalidation.ScopeType))
        {
            modelState.AddModelError(
                nameof(RealtimeInvalidationEvent.ScopeType),
                $"ScopeType '{invalidation.ScopeType}' is not supported.");
        }
        else if (string.Equals(invalidation.ScopeType, RealtimeConstants.Scopes.Enterprise, StringComparison.OrdinalIgnoreCase))
        {
            if (invalidation.ScopeId.HasValue)
            {
                modelState.AddModelError(
                    nameof(RealtimeInvalidationEvent.ScopeId),
                    "ScopeId must be null when ScopeType is Enterprise.");
            }
        }
        else if (invalidation.ScopeId is not > 0)
        {
            modelState.AddModelError(
                nameof(RealtimeInvalidationEvent.ScopeId),
                $"ScopeId must be a positive integer when ScopeType is {invalidation.ScopeType}.");
        }

        if (invalidation.EntityId.HasValue && invalidation.EntityId.Value <= 0)
        {
            modelState.AddModelError(
                nameof(RealtimeInvalidationEvent.EntityId),
                "EntityId must be a positive integer when provided.");
        }

        if (invalidation.OccurredAtUtc == default)
        {
            modelState.AddModelError(
                nameof(RealtimeInvalidationEvent.OccurredAtUtc),
                "OccurredAtUtc is required.");
        }

        if (invalidation.CorrelationId == Guid.Empty)
        {
            modelState.AddModelError(
                nameof(RealtimeInvalidationEvent.CorrelationId),
                "CorrelationId must be a non-empty GUID.");
        }

        return modelState;
    }
}
