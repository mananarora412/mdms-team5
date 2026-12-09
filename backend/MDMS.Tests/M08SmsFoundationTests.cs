using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using MDMS.Application.Notifications;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MDMS.Tests;

public sealed class M08SmsFoundationTests
{
    [Theory]
    [InlineData("+919845010101", "+919845010101")]
    [InlineData("+91 9845010101", "+919845010101")]
    [InlineData("+91-98450-10101", "+919845010101")]
    [InlineData("919845010101", "+919845010101")]
    [InlineData("09845010101", "+919845010101")]
    [InlineData("9845010101", "+919845010101")]
    [InlineData("6000000000", "+916000000000")]
    [InlineData("7999999999", "+917999999999")]
    public void IndianPhoneNumberNormalizer_ValidNumbers_NormalizeToE164(string raw, string expected)
    {
        var ok = IndianPhoneNumberNormalizer.TryNormalize(raw, out var normalized, out var error);

        Assert.True(ok, error);
        Assert.Equal(expected, normalized);
        Assert.Equal(string.Empty, error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("+14155552671")]
    [InlineData("+91 5845010101")]
    [InlineData("1234567890")]
    [InlineData("+91 984501010")]
    [InlineData("+91 98450101011")]
    [InlineData("98450abc01")]
    [InlineData("91+9845010101")]
    public void IndianPhoneNumberNormalizer_InvalidNumbers_FailValidation(string? raw)
    {
        var ok = IndianPhoneNumberNormalizer.TryNormalize(raw, out var normalized, out var error);

        Assert.False(ok);
        Assert.Equal(string.Empty, normalized);
        Assert.NotEmpty(error);
    }

    [Fact]
    public void SmsOptions_DefaultValues_AreValid()
    {
        var options = new SmsOptions();

        var valid = SmsOptions.TryValidate(options, out var error);

        Assert.True(valid, error);
        Assert.Equal(SmsProviders.Simulated, options.Provider);
        Assert.Equal("+91", options.DefaultCountryCode);
    }

    [Theory]
    [InlineData("", "+91", 15)]
    [InlineData("Twilio", "+91", 15)]
    [InlineData("Simulated", "+1", 15)]
    [InlineData("Simulated", "+91", 4)]
    [InlineData("Simulated", "+91", 61)]
    public void SmsOptions_InvalidValues_FailValidation(string provider, string countryCode, int timeoutSeconds)
    {
        var options = new SmsOptions
        {
            Provider = provider,
            DefaultCountryCode = countryCode,
            RequestTimeoutSeconds = timeoutSeconds
        };

        var valid = SmsOptions.TryValidate(options, out var error);

        Assert.False(valid);
        Assert.NotEmpty(error);
    }

    [Fact]
    public async Task SimulatedSmsSender_ValidInput_ReturnsSimulatedResult_DistinctFromRealProviderSubmission()
    {
        var sender = new SimulatedSmsSender(
            Options.Create(new SmsOptions { Provider = SmsProviders.Simulated, SenderId = "MDMSIN" }),
            NullLogger<SimulatedSmsSender>.Instance);

        var result = await sender.SendAsync("+91 9845010101", "Your MDMS bill is generated.", "BILL_GEN_01");

        Assert.True(result.Accepted);
        Assert.True(result.IsSimulated);
        Assert.False(result.IsRetryable);
        Assert.NotNull(result.ProviderMessageId);
        Assert.StartsWith("sim-sms-", result.ProviderMessageId, StringComparison.Ordinal);
        Assert.Null(result.ErrorCode);
        Assert.Null(result.ErrorMessage);

        var realAccepted = SmsSendResult.ProviderAccepted("msg_real_123");
        Assert.True(realAccepted.Accepted);
        Assert.False(realAccepted.IsSimulated);
    }

    [Fact]
    public async Task SimulatedSmsSender_InvalidPhone_ReturnsNonRetryableFailure()
    {
        var sender = new SimulatedSmsSender(
            Options.Create(new SmsOptions()),
            NullLogger<SimulatedSmsSender>.Instance);

        var result = await sender.SendAsync("+14155552671", "Test message");

        Assert.False(result.Accepted);
        Assert.False(result.IsSimulated);
        Assert.False(result.IsRetryable);
        Assert.Null(result.ProviderMessageId);
        Assert.Equal(SmsErrorCodes.InvalidPhoneNumber, result.ErrorCode);
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public async Task SimulatedSmsSender_EmptyAndOverlongMessage_ReturnValidationFailures()
    {
        var sender = new SimulatedSmsSender(
            Options.Create(new SmsOptions()),
            NullLogger<SimulatedSmsSender>.Instance);

        var emptyResult = await sender.SendAsync("+919845010101", "   ");
        Assert.False(emptyResult.Accepted);
        Assert.Equal(SmsErrorCodes.EmptyMessage, emptyResult.ErrorCode);
        Assert.False(emptyResult.IsRetryable);

        var longMessage = new string('A', SmsOptions.MaxMessageLength + 1);
        var longResult = await sender.SendAsync("+919845010101", longMessage);
        Assert.False(longResult.Accepted);
        Assert.Equal(SmsErrorCodes.MessageTooLong, longResult.ErrorCode);
        Assert.False(longResult.IsRetryable);
    }

    [Fact]
    public async Task SimulatedSmsSender_CancelledToken_ThrowsOperationCanceledException()
    {
        var sender = new SimulatedSmsSender(
            Options.Create(new SmsOptions()),
            NullLogger<SimulatedSmsSender>.Instance);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => sender.SendAsync("+919845010101", "Hello", cancellationToken: cts.Token));
    }

    [Fact]
    public async Task AddInfrastructure_ResolvesISmsSender_WithoutHttpContext_AndValidatesSmsOptionsOnStart()
    {
        var validConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=mdms_di_test;Username=postgres;Password=postgres",
                ["Sms:Provider"] = "Simulated",
                ["Sms:SenderId"] = "MDMSDEV",
                ["Sms:DefaultCountryCode"] = "+91",
                ["Sms:RequestTimeoutSeconds"] = "20"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(validConfig);

        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var smsOptions = scope.ServiceProvider.GetRequiredService<IOptions<SmsOptions>>().Value;
        Assert.Equal("Simulated", smsOptions.Provider);
        Assert.Equal("MDMSDEV", smsOptions.SenderId);
        Assert.Equal(20, smsOptions.RequestTimeoutSeconds);

        var smsSender = scope.ServiceProvider.GetRequiredService<ISmsSender>();
        Assert.IsType<SimulatedSmsSender>(smsSender);

        var result = await smsSender.SendAsync("9845010101", "Worker scope test message.");
        Assert.True(result.Accepted);
        Assert.True(result.IsSimulated);

        // Unsupported provider should fail ValidateOnStart when accessed
        var invalidConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=mdms_di_test;Username=postgres;Password=postgres",
                ["Sms:Provider"] = "UnsupportedProvider"
            })
            .Build();

        var invalidServices = new ServiceCollection();
        invalidServices.AddLogging();
        invalidServices.AddInfrastructure(invalidConfig);

        await using var invalidProvider = invalidServices.BuildServiceProvider();
        Assert.Throws<OptionsValidationException>(
            () => invalidProvider.GetRequiredService<IOptions<SmsOptions>>().Value);
    }
}
