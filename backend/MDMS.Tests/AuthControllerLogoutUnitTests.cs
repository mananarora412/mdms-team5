using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MDMS.API.Controllers;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Tests;

public sealed class AuthControllerLogoutUnitTests
{
    [Fact]
    public async Task Logout_AuditsValidatedBearerSubjectAsActor()
    {
        var auditWriter = new RecordingAuditWriter();
        var controller = CreateController(auditWriter, authenticatedUserId: 42);

        var response = await controller.Logout(CancellationToken.None);

        Assert.IsType<OkObjectResult>(response.Result);
        var entry = Assert.Single(auditWriter.Entries);
        Assert.Equal(42, entry.ActorUserId);
        Assert.Equal("Auth.Logout", entry.Action);
        Assert.Equal("User:42", entry.Resource);
        Assert.Equal("Success", entry.Status);
        Assert.Contains("stateless logout", entry.Details, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Logout_WithoutAuthenticatedBearerRemainsAnonymousAndUnattributed()
    {
        var auditWriter = new RecordingAuditWriter();
        var controller = CreateController(auditWriter, authenticatedUserId: null);

        var response = await controller.Logout(CancellationToken.None);

        Assert.IsType<OkObjectResult>(response.Result);
        Assert.Empty(auditWriter.Entries);
    }

    private static AuthController CreateController(RecordingAuditWriter auditWriter, int? authenticatedUserId)
    {
        var claims = authenticatedUserId is int userId
            ? new[] { new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()) }
            : [];
        var identity = new ClaimsIdentity(claims, authenticatedUserId.HasValue ? "Bearer" : null);
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(identity)
        };

        return new AuthController(null!, null!, auditWriter)
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };
    }

    private sealed class RecordingAuditWriter : IAuditWriter
    {
        public List<AuditEntry> Entries { get; } = [];

        public void Add(AuditEntry entry) => Entries.Add(entry);

        public Task WriteIndependentAsync(AuditEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }
}
