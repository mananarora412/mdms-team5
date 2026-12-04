using MDMS.API.Configuration;
using MDMS.Application.Configuration;

namespace MDMS.Tests;

public class ConfigurationOptionsTests
{
    [Fact]
    public void CorsOptions_ValidOrigins_Succeeds()
    {
        var options = new CorsOptions { AllowedOrigins = ["http://localhost:5173"] };

        var valid = CorsOptions.TryValidate(options, isDevelopment: false, out var error);

        Assert.True(valid);
        Assert.Equal(string.Empty, error);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("")]
    [InlineData("not-a-uri")]
    [InlineData("ftp://localhost:5173")]
    public void CorsOptions_InvalidOrWildcardOrigin_Fails(string origin)
    {
        var options = new CorsOptions { AllowedOrigins = [origin] };

        var valid = CorsOptions.TryValidate(options, isDevelopment: true, out var error);

        Assert.False(valid);
        Assert.NotEmpty(error);
    }

    [Fact]
    public void CorsOptions_EmptyOrigins_Fails()
    {
        var options = new CorsOptions { AllowedOrigins = [] };

        Assert.False(CorsOptions.TryValidate(options, isDevelopment: false, out _));
        Assert.False(CorsOptions.TryValidate(options, isDevelopment: true, out _));
    }

    [Fact]
    public void JwtOptions_BaselineAllowsUnsetSigningKey_ForPhase1Startup()
    {
        var options = new JwtOptions
        {
            Issuer = "MDMS.API",
            Audience = "MDMS.Clients",
            SigningKey = string.Empty,
            AccessTokenLifetimeMinutes = 60
        };

        Assert.True(JwtOptions.TryValidateBaseline(options, out _));
        Assert.False(JwtOptions.TryValidateRequired(options, out _));
    }

    [Fact]
    public void JwtOptions_RejectsShortSigningKey()
    {
        var options = new JwtOptions
        {
            Issuer = "MDMS.API",
            Audience = "MDMS.Clients",
            SigningKey = "too-short-key",
            AccessTokenLifetimeMinutes = 60
        };

        Assert.False(JwtOptions.TryValidateBaseline(options, out _));
        Assert.False(JwtOptions.TryValidateRequired(options, out _));
    }

    [Fact]
    public void JwtOptions_ValidRequiredOptions_Succeeds()
    {
        var options = new JwtOptions
        {
            Issuer = "MDMS.API",
            Audience = "MDMS.Clients",
            SigningKey = new string('k', JwtOptions.MinimumSigningKeyLength),
            AccessTokenLifetimeMinutes = 30
        };

        Assert.True(JwtOptions.TryValidateRequired(options, out _));
    }

    [Fact]
    public void SmtpOptions_BaselineAllowsUnsetHost_ForPhase1Startup()
    {
        var options = new SmtpOptions { Host = string.Empty, Port = 587 };

        Assert.True(SmtpOptions.TryValidateBaseline(options, out _));
        Assert.False(SmtpOptions.TryValidateRequired(options, out _));
    }

    [Fact]
    public void SmtpOptions_InvalidPort_Fails()
    {
        var options = new SmtpOptions { Host = "smtp.example.com", Port = 70000, SenderEmail = "noreply@example.com" };

        Assert.False(SmtpOptions.TryValidateBaseline(options, out _));
        Assert.False(SmtpOptions.TryValidateRequired(options, out _));
    }
}
