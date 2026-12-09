using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    IAuthService authService,
    IProfileService profileService,
    IAuditWriter auditWriter) : ControllerBase
{
    public const string LoginRateLimitPolicy = "auth-login";

    [AllowAnonymous]
    [EnableRateLimiting(LoginRateLimitPolicy)]
    [HttpPost("login")]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status423Locked)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<LoginResponse>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authService.LoginAsync(request, cancellationToken);
        if (!result.Succeeded || result.Value is null)
        {
            return ToProblemResult(result.Error!);
        }

        return Ok(result.Value);
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(AuthUserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AuthUserDto>> Me(CancellationToken cancellationToken)
    {
        var sub = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!int.TryParse(sub, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId) || userId <= 0)
        {
            return ToProblemResult(new AuthError(
                StatusCodes.Status401Unauthorized,
                "invalid_token",
                "Authentication required.",
                "The authentication token does not contain a valid user identifier."));
        }

        var result = await authService.GetCurrentSessionAsync(userId, cancellationToken);
        if (!result.Succeeded || result.Value is null)
        {
            return ToProblemResult(result.Error!);
        }

        return Ok(result.Value);
    }

    [Authorize]
    [HttpGet("context")]
    [ProducesResponseType(typeof(ClientConfigurationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ClientConfigurationDto>> ClientContext(CancellationToken cancellationToken)
    {
        var result = await authService.GetClientConfigurationAsync(cancellationToken);
        return result.Succeeded && result.Value is not null
            ? Ok(result.Value)
            : ToProblemResult(result.Error!);
    }

    [Authorize]
    [HttpPost("activity")]
    [ProducesResponseType(typeof(SessionActivityResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<SessionActivityResponse>> RecordActivity(CancellationToken cancellationToken)
    {
        var sub = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!int.TryParse(sub, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId) || userId <= 0)
        {
            return ToProblemResult(new AuthError(
                StatusCodes.Status401Unauthorized,
                "invalid_token",
                "Authentication required.",
                "The authentication token does not contain a valid user identifier."));
        }

        var result = await authService.RecordActivityAsync(userId, cancellationToken);
        return result.Succeeded && result.Value is not null
            ? Ok(result.Value)
            : ToProblemResult(result.Error!);
    }

    [AllowAnonymous]
    [HttpPost("logout")]
    [ProducesResponseType(typeof(LogoutResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<LogoutResponse>> Logout(CancellationToken cancellationToken)
    {
        // Logout remains anonymous for clients that cannot send the backend token.
        // When a validated bearer token is present, record its actor without storing
        // token or credential material.
        if (User.Identity?.IsAuthenticated == true &&
            int.TryParse(
                User.FindFirstValue(JwtRegisteredClaimNames.Sub),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var userId) &&
            userId > 0)
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(
                    userId,
                    "Auth.Logout",
                    $"User:{userId}",
                    "Success",
                    "Authenticated client requested stateless logout; access token revocation is not performed."),
                cancellationToken);
        }

        return Ok(new LogoutResponse(
            "Logged out. Discard the access token on the client; stateless JWT access tokens remain valid until expiry."));
    }

    [AllowAnonymous]
    [EnableRateLimiting(LoginRateLimitPolicy)]
    [HttpPost("forgot-password")]
    [ProducesResponseType(typeof(ForgotPasswordResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ForgotPasswordResponse>> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authService.ForgotPasswordAsync(request, cancellationToken);
        return result.Succeeded && result.Value is not null
            ? Ok(result.Value)
            : ToProblemResult(result.Error!);
    }

    [AllowAnonymous]
    [EnableRateLimiting(LoginRateLimitPolicy)]
    [HttpPost("reset-password")]
    [ProducesResponseType(typeof(PasswordActionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<PasswordActionResponse>> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authService.ResetPasswordAsync(request, cancellationToken);
        return result.Succeeded && result.Value is not null
            ? Ok(result.Value)
            : ToProblemResult(result.Error!);
    }

    [AllowAnonymous]
    [EnableRateLimiting(LoginRateLimitPolicy)]
    [HttpPost("setup-password")]
    [ProducesResponseType(typeof(PasswordActionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<PasswordActionResponse>> SetupPassword(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authService.SetupPasswordAsync(request, cancellationToken);
        return result.Succeeded && result.Value is not null
            ? Ok(result.Value)
            : ToProblemResult(result.Error!);
    }

    [Authorize]
    [HttpPost("change-password")]
    [ProducesResponseType(typeof(ChangePasswordResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await profileService.ChangePasswordAsync(request, cancellationToken));

    private ObjectResult ToProblemResult(AuthError error)
    {
        var problemDetails = ProblemDetailsFactory.CreateProblemDetails(
            HttpContext,
            statusCode: error.StatusCode,
            title: error.Title,
            detail: error.Detail,
            instance: HttpContext.Request.Path);

        problemDetails.Extensions["errorCode"] = error.ErrorCode;

        return new ObjectResult(problemDetails)
        {
            StatusCode = error.StatusCode
        };
    }
}
