using MDMS.Application.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace MDMS.API.Middleware;

public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger,
    IProblemDetailsService problemDetailsService)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            logger.LogDebug(
                "Request {Method} {Path} was canceled by the client (TraceId: {TraceId}).",
                context.Request.Method,
                context.Request.Path,
                context.TraceIdentifier);

            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = 499;
            }
        }
        catch (ForbiddenAccessException ex)
        {
            logger.LogWarning(
                "Authorization scope rejected for {Method} {Path} (TraceId: {TraceId}, ErrorCode: {ErrorCode}).",
                context.Request.Method,
                context.Request.Path,
                context.TraceIdentifier,
                ex.ErrorCode);

            if (context.Response.HasStarted)
            {
                throw;
            }

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status403Forbidden;

            var problemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Access denied.",
                Detail = ex.Message,
                Instance = context.Request.Path,
            };
            problemDetails.Extensions["errorCode"] = ex.ErrorCode;
            problemDetails.Extensions["traceId"] = context.TraceIdentifier;

            await problemDetailsService.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = problemDetails
            });
        }
        catch (PaymentOperationException ex)
        {
            logger.LogWarning(
                "Payment operation rejected for {Method} {Path} (TraceId: {TraceId}, StatusCode: {StatusCode}, ErrorCode: {ErrorCode}).",
                context.Request.Method,
                context.Request.Path,
                context.TraceIdentifier,
                ex.StatusCode,
                ex.ErrorCode);

            if (context.Response.HasStarted)
            {
                throw;
            }

            context.Response.Clear();
            context.Response.StatusCode = ex.StatusCode;

            ProblemDetails problemDetails;
            if (ex.FieldErrors is { Count: > 0 })
            {
                var modelState = new ModelStateDictionary();
                foreach (var (field, messages) in ex.FieldErrors)
                {
                    foreach (var message in messages)
                    {
                        modelState.AddModelError(field, message);
                    }
                }

                var validationDetails = new ValidationProblemDetails(modelState)
                {
                    Status = ex.StatusCode,
                    Title = ex.Title,
                    Detail = ex.Message,
                    Instance = context.Request.Path
                };
                problemDetails = validationDetails;
            }
            else
            {
                problemDetails = new ProblemDetails
                {
                    Status = ex.StatusCode,
                    Title = ex.Title,
                    Detail = ex.Message,
                    Instance = context.Request.Path
                };
            }

            problemDetails.Extensions["errorCode"] = ex.ErrorCode;
            problemDetails.Extensions["traceId"] = context.TraceIdentifier;

            await problemDetailsService.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = problemDetails
            });
        }
        catch (ConcurrencyConflictException ex)
        {
            logger.LogWarning(
                "Concurrency conflict for {Method} {Path} (TraceId: {TraceId}).",
                context.Request.Method,
                context.Request.Path,
                context.TraceIdentifier);

            if (context.Response.HasStarted)
            {
                throw;
            }

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status409Conflict;

            var problemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Concurrency conflict.",
                Detail = ex.Message,
                Instance = context.Request.Path,
            };
            problemDetails.Extensions["errorCode"] = ex.ErrorCode;
            problemDetails.Extensions["traceId"] = context.TraceIdentifier;

            await problemDetailsService.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = problemDetails
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception while processing {Method} {Path} (TraceId: {TraceId})",
                context.Request.Method, context.Request.Path, context.TraceIdentifier);

            if (context.Response.HasStarted)
            {
                throw;
            }

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;

            var problemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Detail = "An unexpected error occurred while processing the request.",
                Instance = context.Request.Path,
            };
            problemDetails.Extensions["traceId"] = context.TraceIdentifier;

            await problemDetailsService.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = problemDetails
            });
        }
    }
}
