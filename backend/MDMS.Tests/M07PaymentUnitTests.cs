using MDMS.Application.Configuration;
using MDMS.Application.Exceptions;
using MDMS.Application.Payments;
using MDMS.Infrastructure.Services;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace MDMS.Tests;

public sealed class M07PaymentUnitTests
{
    [Fact]
    public void PaymentOptions_TryValidate_EnforcesOrderExpiryBounds()
    {
        Assert.True(PaymentOptions.TryValidate(new PaymentOptions(), out var okError));
        Assert.Equal(string.Empty, okError);

        Assert.True(PaymentOptions.TryValidate(new PaymentOptions { OrderExpiryMinutes = 1 }, out _));
        Assert.True(PaymentOptions.TryValidate(new PaymentOptions { OrderExpiryMinutes = 1440 }, out _));

        Assert.False(PaymentOptions.TryValidate(new PaymentOptions { OrderExpiryMinutes = 0 }, out var lowError));
        Assert.NotEmpty(lowError);

        Assert.False(PaymentOptions.TryValidate(new PaymentOptions { OrderExpiryMinutes = 1441 }, out var highError));
        Assert.NotEmpty(highError);
    }

    [Theory]
    [InlineData(1276.80, "INR", 127680L)]
    [InlineData(1301.80, "inr", 130180L)]
    [InlineData(0.01, "INR", 1L)]
    [InlineData(50.00, "INR", 5000L)]
    public void CurrencyMinorUnitHelper_ConvertsValidInrAmounts_Exactly(decimal amount, string currency, long expectedPaise)
    {
        var minorUnits = CurrencyMinorUnitHelper.ToMinorUnits(amount, currency);
        Assert.Equal(expectedPaise, minorUnits);
    }

    [Theory]
    [InlineData(0.00, "INR", "invalid_payable_amount")]
    [InlineData(-25.00, "INR", "invalid_payable_amount")]
    [InlineData(12.345, "INR", "invalid_amount_precision")]
    [InlineData(100.00, "USD", "unsupported_currency")]
    [InlineData(100.00, "", "invalid_currency")]
    public void CurrencyMinorUnitHelper_RejectsInvalidAmountsAndCurrencies(decimal amount, string currency, string expectedErrorCode)
    {
        var ex = Assert.Throws<PaymentOperationException>(() => CurrencyMinorUnitHelper.ToMinorUnits(amount, currency));
        Assert.Equal(expectedErrorCode, ex.ErrorCode);
    }

    [Fact]
    public async Task MockPaymentGateway_GeneratesIdentifiableMockIds_AndRejectsRazorpayFormats()
    {
        var gateway = new MockPaymentGateway(Options.Create(new PaymentOptions
        {
            EnableMockProvider = true,
            OrderExpiryMinutes = 30
        }));

        Assert.Equal("Mock", gateway.ProviderName);

        var order = await gateway.CreateOrderAsync(101, 127680, "INR", "idem-key-123456");
        Assert.True(order.Succeeded);
        Assert.NotNull(order.GatewayOrderId);
        Assert.StartsWith("MOCK-ORD-101-", order.GatewayOrderId, StringComparison.Ordinal);
        Assert.DoesNotContain("order_", order.GatewayOrderId, StringComparison.OrdinalIgnoreCase);

        var mockPaymentId = MockPaymentGateway.GenerateMockPaymentId(42);
        Assert.StartsWith("MOCK-PAY-000042-", mockPaymentId, StringComparison.Ordinal);

        var verified = await gateway.VerifyPaymentAsync(order.GatewayOrderId!, mockPaymentId, null, 127680, "INR");
        Assert.True(verified.Succeeded);
        Assert.True(verified.IsCaptured);
        Assert.Equal(mockPaymentId, verified.GatewayPaymentId);

        var rejectedRazorpayOrder = await gateway.VerifyPaymentAsync("order_fake123", mockPaymentId, null, 127680, "INR");
        Assert.False(rejectedRazorpayOrder.Succeeded);
        Assert.Equal("invalid_mock_order_id", rejectedRazorpayOrder.ErrorCode);

        var rejectedRazorpayPayment = await gateway.VerifyPaymentAsync(order.GatewayOrderId!, "pay_fake123", null, 127680, "INR");
        Assert.False(rejectedRazorpayPayment.Succeeded);
        Assert.Equal("invalid_mock_payment_id", rejectedRazorpayPayment.ErrorCode);
    }

    [Fact]
    public async Task MockPaymentGateway_RespectsEnablementAndProductionGuard()
    {
        var disabledGateway = new MockPaymentGateway(Options.Create(new PaymentOptions
        {
            EnableMockProvider = false
        }));
        var disabledResult = await disabledGateway.CreateOrderAsync(1, 5000, "INR", "idem-key-123456");
        Assert.False(disabledResult.Succeeded);
        Assert.Equal("mock_provider_disabled", disabledResult.ErrorCode);

        var prodEnv = new StubHostEnvironment(Environments.Production);
        var prodBlockedGateway = new MockPaymentGateway(
            Options.Create(new PaymentOptions { EnableMockProvider = true, AllowMockInProduction = false }),
            prodEnv);
        var prodBlocked = await prodBlockedGateway.CreateOrderAsync(1, 5000, "INR", "idem-key-123456");
        Assert.False(prodBlocked.Succeeded);
        Assert.Equal("mock_provider_disabled", prodBlocked.ErrorCode);
    }

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "MDMS.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
