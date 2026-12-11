extern alias RazorWeb;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using RazorSharedResource = RazorWeb::MDMS.Web.SharedResource;
using RazorAuthUserApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.AuthUserApiResponse;
using RazorBillDetailApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.BillDetailApiResponse;
using RazorBillListItemApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.BillListItemApiResponse;
using RazorChartSeriesApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.ChartSeriesApiResponse;
using RazorClientConfigurationApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.ClientConfigurationApiResponse;
using RazorCreatePaymentOrderApiRequest = RazorWeb::MDMS.Web.Services.ApiClient.CreatePaymentOrderApiRequest;
using RazorEndUserBillsViewModel = RazorWeb::MDMS.Web.ViewModels.EndUserBillsViewModel;
using RazorEndUserController = RazorWeb::MDMS.Web.Controllers.EndUserController;
using RazorEndUserDashboardApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.EndUserDashboardApiResponse;
using RazorEndUserDashboardViewModel = RazorWeb::MDMS.Web.ViewModels.EndUserDashboardViewModel;
using RazorEnterpriseFormatting = RazorWeb::MDMS.Web.Services.Formatting.EnterpriseFormatting;
using RazorExecuteMockPaymentApiRequest = RazorWeb::MDMS.Web.Services.ApiClient.ExecuteMockPaymentApiRequest;
using RazorICurrentUserAccessor = RazorWeb::MDMS.Web.Services.Auth.ICurrentUserAccessor;
using RazorIMdmsApiClient = RazorWeb::MDMS.Web.Services.ApiClient.IMdmsApiClient;
using RazorMdmsApiClient = RazorWeb::MDMS.Web.Services.ApiClient.MdmsApiClient;
using RazorPagedApiResponse = RazorWeb::MDMS.Web.Services.ApiClient;
using RazorPaymentOrderApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.PaymentOrderApiResponse;
using RazorPaymentPagedApiQuery = RazorWeb::MDMS.Web.Services.ApiClient.PaymentPagedApiQuery;
using RazorPaymentReceiptMetadataApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.PaymentReceiptMetadataApiResponse;
using RazorPaymentResultApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.PaymentResultApiResponse;
using RazorPaymentTransactionApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.PaymentTransactionApiResponse;
using RazorUnreadCountApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.UnreadCountApiResponse;
using RazorUserApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.UserApiResponse;
using RazorVerifyRazorpayPaymentApiRequest = RazorWeb::MDMS.Web.Services.ApiClient.VerifyRazorpayPaymentApiRequest;

namespace MDMS.Tests;

public sealed class RazorEndUserPaymentsTests
{
    [Fact]
    public async Task MdmsApiClient_CreatePaymentOrder_PostsPayloadAndDeserializesRazorpayOrder()
    {
        var handler = new RoutingStubHandler((req, _) =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.Equal("api/bills/600/payments/order", req.RequestUri?.AbsolutePath.TrimStart('/'));
            return Task.FromResult(JsonOk(new RazorPaymentOrderApiResponse(
                PaymentTransactionId: 42,
                BillId: 600,
                Provider: "Razorpay",
                GatewayOrderId: "order_test_123",
                Amount: 1562.95m,
                AmountMinorUnits: 156295,
                Currency: "INR",
                ExpiresAtUtc: DateTime.UtcNow.AddMinutes(30),
                RazorpayKeyId: "rzp_test_public123")));
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://mdms-api.test/") };
        var client = new RazorMdmsApiClient(http);

        var result = await client.CreatePaymentOrderAsync(
            600,
            new RazorCreatePaymentOrderApiRequest("Razorpay", "UPI", "idem-600-1"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(42, result.Value!.PaymentTransactionId);
        Assert.Equal("order_test_123", result.Value.GatewayOrderId);
        Assert.Equal("rzp_test_public123", result.Value.RazorpayKeyId);
        Assert.Equal(156295, result.Value.AmountMinorUnits);
        Assert.Contains("idem-600-1", handler.LastBody);
    }

    [Fact]
    public async Task MdmsApiClient_ExecuteMockPayment_And_VerifyRazorpayPayment_PreserveErrorCodes()
    {
        var handler = new RoutingStubHandler((req, _) =>
        {
            var path = req.RequestUri?.AbsolutePath.TrimStart('/');
            if (path == "api/bills/600/payments/mock")
            {
                return Task.FromResult(JsonOk(new RazorPaymentResultApiResponse(
                    PaymentTransactionId: 42,
                    BillId: 600,
                    Provider: "Mock",
                    PaymentMethod: "UPI",
                    Amount: 1562.95m,
                    Currency: "INR",
                    Status: "Succeeded",
                    GatewayOrderId: "mock_order_42",
                    GatewayPaymentId: "mock_pay_42",
                    ReceiptNumber: "RCPT-2026-00042",
                    FailureCode: null,
                    FailureReason: null,
                    CreatedAtUtc: DateTime.UtcNow,
                    VerifiedAtUtc: DateTime.UtcNow,
                    CompletedAtUtc: DateTime.UtcNow)));
            }

            return Task.FromResult(ProblemJson(
                HttpStatusCode.BadRequest,
                "invalid_razorpay_signature",
                "Signature verification failed."));
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://mdms-api.test/") };
        var client = new RazorMdmsApiClient(http);

        var mockResult = await client.ExecuteMockPaymentAsync(
            600,
            new RazorExecuteMockPaymentApiRequest(42, "UPI", "Success"));

        Assert.True(mockResult.IsSuccess);
        Assert.Equal("Succeeded", mockResult.Value!.Status);
        Assert.Equal("RCPT-2026-00042", mockResult.Value.ReceiptNumber);

        var badVerify = await client.VerifyRazorpayPaymentAsync(
            new RazorVerifyRazorpayPaymentApiRequest(42, "order_1", "pay_1", "bad_sig"));

        Assert.False(badVerify.IsSuccess);
        Assert.Equal(StatusCodes.Status400BadRequest, badVerify.StatusCode);
        Assert.Equal("invalid_razorpay_signature", badVerify.ErrorCode);
    }

    [Fact]
    public async Task MdmsApiClient_GetPaymentsPaged_And_ReceiptEndpoints_ForwardParametersAndHandleConflict()
    {
        var handler = new RoutingStubHandler((req, _) =>
        {
            var path = req.RequestUri?.AbsolutePath.TrimStart('/');
            if (path == "api/payments/paged")
            {
                var paged = new RazorPagedApiResponse.PagedApiResponse<RazorPaymentTransactionApiResponse>(
                    Items:
                    [
                        new RazorPaymentTransactionApiResponse(
                            PaymentTransactionId: 77,
                            BillId: 600,
                            MeterId: 22,
                            MeterNumber: "KA-MNG-0022",
                            BillingMonth: "2026-10-01",
                            UserId: 2,
                            CustomerName: "Ananya Shenoy",
                            Provider: "Mock",
                            PaymentMethod: "UPI",
                            Amount: 1562.95m,
                            Currency: "INR",
                            Status: "Succeeded",
                            GatewayOrderId: "mock_order_77",
                            GatewayPaymentId: "mock_pay_77",
                            ReceiptNumber: "RCPT-77",
                            FailureReason: null,
                            CreatedAtUtc: DateTime.UtcNow,
                            CompletedAtUtc: DateTime.UtcNow)
                    ],
                    Page: 2,
                    PageSize: 8,
                    TotalCount: 9,
                    TotalPages: 2,
                    HasPrevious: true,
                    HasNext: false);
                return Task.FromResult(JsonOk(paged));
            }

            if (path == "api/payments/77/receipt/metadata")
            {
                return Task.FromResult(JsonOk(new RazorPaymentReceiptMetadataApiResponse(
                    PaymentTransactionId: 77,
                    ReceiptNumber: "RCPT-77",
                    BillId: 600,
                    MeterNumber: "KA-MNG-0022",
                    CustomerName: "Ananya Shenoy",
                    BillingMonth: "2026-10-01",
                    Amount: 1562.95m,
                    Currency: "INR",
                    Provider: "Mock",
                    PaymentMethod: "UPI",
                    GatewayPaymentId: "mock_pay_77",
                    CompletedAtUtc: DateTime.UtcNow)));
            }

            if (path == "api/payments/77/receipt")
            {
                var pdf = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent("%PDF-1.4 mock receipt"u8.ToArray())
                };
                pdf.Content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
                pdf.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
                {
                    FileName = "payment-receipt-77.pdf"
                };
                return Task.FromResult(pdf);
            }

            return Task.FromResult(ProblemJson(
                HttpStatusCode.Conflict,
                "receipt_not_available",
                "Receipt only available for Succeeded payments."));
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://mdms-api.test/") };
        var client = new RazorMdmsApiClient(http);

        var pagedResult = await client.GetPaymentsPagedAsync(new RazorPaymentPagedApiQuery
        {
            BillId = 600,
            Status = "Succeeded",
            Provider = "Mock",
            Search = "RCPT-77",
            Page = 2,
            PageSize = 8,
            SortBy = "createdAtUtc",
            SortDir = "desc",
        });

        Assert.True(pagedResult.IsSuccess);
        Assert.Single(pagedResult.Value!.Items);
        Assert.Contains("billId=600", handler.LastUri?.Query);
        Assert.Contains("status=Succeeded", handler.LastUri?.Query);
        Assert.Contains("provider=Mock", handler.LastUri?.Query);
        Assert.Contains("search=RCPT-77", handler.LastUri?.Query);

        var metaResult = await client.GetPaymentReceiptMetadataAsync(77);
        Assert.True(metaResult.IsSuccess);
        Assert.Equal("RCPT-77", metaResult.Value!.ReceiptNumber);

        var pdfResult = await client.DownloadPaymentReceiptPdfAsync(77);
        Assert.True(pdfResult.IsSuccess);
        Assert.Equal("application/pdf", pdfResult.Value!.ContentType);
        Assert.Equal("payment-receipt-77.pdf", pdfResult.Value.FileName);

        var failedReceipt = await client.DownloadPaymentReceiptPdfAsync(999);
        Assert.False(failedReceipt.IsSuccess);
        Assert.Equal(StatusCodes.Status409Conflict, failedReceipt.StatusCode);
    }

    [Fact]
    public async Task EndUserController_Bills_HistoryTab_MapsTransactionsAndActiveTab()
    {
        var handler = new RoutingStubHandler((req, _) =>
        {
            var path = req.RequestUri?.AbsolutePath.TrimStart('/');
            if (path == "api/notifications/unread-count")
            {
                return Task.FromResult(JsonOk(new RazorUnreadCountApiResponse(3)));
            }

            if (path == "api/payments/paged")
            {
                var paged = new RazorPagedApiResponse.PagedApiResponse<RazorPaymentTransactionApiResponse>(
                    Items:
                    [
                        new RazorPaymentTransactionApiResponse(
                            PaymentTransactionId: 88,
                            BillId: 601,
                            MeterId: 22,
                            MeterNumber: "KA-MNG-0022",
                            BillingMonth: "2026-10-01",
                            UserId: 2,
                            CustomerName: "Ananya Shenoy",
                            Provider: "Mock",
                            PaymentMethod: "UPI",
                            Amount: 1500m,
                            Currency: "INR",
                            Status: "Succeeded",
                            GatewayOrderId: "mock_order_88",
                            GatewayPaymentId: "mock_pay_88",
                            ReceiptNumber: "RCPT-88",
                            FailureReason: null,
                            CreatedAtUtc: DateTime.UtcNow,
                            CompletedAtUtc: DateTime.UtcNow)
                    ],
                    Page: 1,
                    PageSize: 8,
                    TotalCount: 1,
                    TotalPages: 1,
                    HasPrevious: false,
                    HasNext: false);
                return Task.FromResult(JsonOk(paged));
            }

            return Task.FromResult(JsonOk(new { }));
        });

        var controller = CreateController(handler, authenticatedUserId: 2);
        var result = await controller.Bills(tab: "history", historyStatus: "Succeeded", historyProvider: "Mock");

        var viewResult = Assert.IsType<ViewResult>(result);
        var vm = Assert.IsType<RazorEndUserBillsViewModel>(viewResult.Model);
        Assert.Equal("history", vm.ActiveTab);
        Assert.True(vm.Tabs!.Tabs.Single(t => t.Key == "history").IsActive);
        Assert.Single(vm.HistoryRows);
        Assert.True(vm.HistoryRows[0].IsSucceeded);
        Assert.Equal("RCPT-88", vm.HistoryRows[0].ReferenceLabel);
        Assert.Contains("88", vm.HistoryRows[0].ReceiptDownloadUrl);
    }

    [Fact]
    public async Task EndUserController_BillsHistoryDenied_DoesNotRequestPaymentHistory()
    {
        var paymentRequestMade = false;
        var handler = new RoutingStubHandler((req, _) =>
        {
            if (req.RequestUri?.AbsolutePath.TrimStart('/') == "api/payments/paged")
                paymentRequestMade = true;
            return Task.FromResult(JsonOk(new { }));
        });

        var controller = CreateController(handler, authenticatedUserId: 2, historyPermissionGranted: false);
        var result = await controller.Bills(tab: "history");

        var viewResult = Assert.IsType<ViewResult>(result);
        var vm = Assert.IsType<RazorEndUserBillsViewModel>(viewResult.Model);
        Assert.True(vm.HistoryPermissionDenied);
        Assert.False(paymentRequestMade);
        Assert.Equal("payments.history.view", vm.Tabs!.Tabs.Single(t => t.Key == "history").PermissionKey);
    }

    [Fact]
    public async Task EndUserController_Dashboard_LastPaymentCardLinksToHistoryTab()
    {
        var handler = new RoutingStubHandler((req, _) =>
        {
            var path = req.RequestUri?.AbsolutePath.TrimStart('/');
            if (path == "api/notifications/unread-count")
            {
                return Task.FromResult(JsonOk(new RazorUnreadCountApiResponse(1)));
            }

            if (path == "api/dashboards/end-user")
            {
                return Task.FromResult(JsonOk(new RazorEndUserDashboardApiResponse(
                    UserId: 2,
                    CustomerName: "Ananya Shenoy",
                    ZoneId: 1,
                    ZoneName: "Mangalore",
                    MeterCount: 1,
                    ActiveMeterCount: 1,
                    SourceMeterId: 22,
                    SourceMeterNumber: "KA-MNG-0022",
                    LastSyncedAt: DateTime.UtcNow,
                    LastReadingSource: "Simulator",
                    LatestReadingDate: new DateOnly(2026, 11, 28),
                    CurrentConsumptionKwh: 120m,
                    LatestDayConsumptionKwh: 5m,
                    HasConsumptionData: true,
                    CurrentBillId: 600,
                    CurrentBillingMonth: new DateOnly(2026, 10, 1),
                    CurrentBillAmount: 1562.95m,
                    CurrentBillDueDate: new DateOnly(2026, 11, 12),
                    CurrentBillStatus: "Pending",
                    OutstandingBalance: 1562.95m,
                    UnpaidBillCount: 1,
                    LastPaymentAmount: 1200m,
                    LastPaidOn: new DateOnly(2026, 10, 10),
                    Unit: "kWh",
                    Currency: "INR",
                    Meters: [])));
            }

            return Task.FromResult(JsonOk(new RazorChartSeriesApiResponse(
                Scope: "end-user",
                ScopeId: 2,
                MeterId: null,
                TimeRange: "Week",
                Granularity: "Daily",
                From: new DateOnly(2026, 11, 21),
                To: new DateOnly(2026, 11, 28),
                PreviousFrom: new DateOnly(2026, 11, 14),
                PreviousTo: new DateOnly(2026, 11, 21),
                Unit: "kWh",
                TotalCurrentKwh: 50m,
                TotalPreviousKwh: 45m,
                AveragePerBucketKwh: 7.1m,
                ChangePercent: 11m,
                PeakLabel: "Mon",
                PeakKwh: 10m,
                HasData: true,
                Points: [])));
        });

        var controller = CreateController(handler, authenticatedUserId: 2);
        var result = await controller.Dashboard();

        var viewResult = Assert.IsType<ViewResult>(result);
        var vm = Assert.IsType<RazorEndUserDashboardViewModel>(viewResult.Model);
        var lastPaymentCard = vm.SummaryCards[^1];
        Assert.Contains("tab=history", lastPaymentCard.Url);
    }

    [Fact]
    public async Task EndUserController_CreatePaymentOrder_PropagatesRazorpayDisabledWithoutSilentMockFallback()
    {
        var handler = new RoutingStubHandler((req, _) => Task.FromResult(ProblemJson(
            HttpStatusCode.BadRequest,
            "razorpay_provider_disabled",
            "Razorpay payment provider is not enabled.")));

        var controller = CreateController(handler, authenticatedUserId: 2);
        var result = await controller.CreatePaymentOrder(
            600,
            new RazorCreatePaymentOrderApiRequest("Razorpay", "UPI", "idem-1"));

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, objectResult.StatusCode);
        var serialized = JsonSerializer.Serialize(objectResult.Value);
        Assert.Contains("razorpay_provider_disabled", serialized);
        Assert.Equal("api/bills/600/payments/order", handler.LastUri?.AbsolutePath.TrimStart('/'));
    }

    [Fact]
    public async Task EndUserController_PaymentAndReceiptEndpoints_EnforceAuthAndMapForbiddenConflict()
    {
        var handler = new RoutingStubHandler((req, _) =>
        {
            var path = req.RequestUri?.AbsolutePath.TrimStart('/');
            if (path == "api/payments/500/receipt")
            {
                return Task.FromResult(ProblemJson(HttpStatusCode.Forbidden, "forbidden", "Foreign payment."));
            }

            if (path == "api/payments/501/receipt")
            {
                return Task.FromResult(ProblemJson(HttpStatusCode.Conflict, "receipt_not_available", "Not succeeded."));
            }

            return Task.FromResult(JsonOk(new { }));
        });

        var anonController = CreateController(handler, authenticatedUserId: null);
        Assert.IsType<UnauthorizedResult>(await anonController.ExecuteMockPayment(
            600,
            new RazorExecuteMockPaymentApiRequest(1, "UPI", "Success")));

        var consumerController = CreateController(handler, authenticatedUserId: 2);
        Assert.IsType<ForbidResult>(await consumerController.DownloadPaymentReceiptPdf(500));

        var conflict = Assert.IsType<ObjectResult>(await consumerController.DownloadPaymentReceiptPdf(501));
        Assert.Equal(StatusCodes.Status409Conflict, conflict.StatusCode);
    }

    private static RazorEndUserController CreateController(
        RoutingStubHandler handler,
        int? authenticatedUserId,
        bool historyPermissionGranted = true)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://mdms-api.test/") };
        var apiClient = new RazorMdmsApiClient(http);
        var accessor = new StubCurrentUserAccessor(authenticatedUserId, historyPermissionGranted);
        var formatting = new RazorEnterpriseFormatting(accessor);
        var httpContext = new DefaultHttpContext();

        return new RazorEndUserController(apiClient, accessor, formatting, new PassthroughLocalizer())
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            Url = new StubBillsUrlHelper(new ActionContext(httpContext, new RouteData(), new ActionDescriptor())),
        };
    }

    private static HttpResponseMessage JsonOk<T>(T value) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };

    private static HttpResponseMessage ProblemJson(HttpStatusCode statusCode, string errorCode, string detail) =>
        new(statusCode)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { title = "Error", status = (int)statusCode, detail, errorCode }),
                Encoding.UTF8,
                "application/problem+json"),
        };

    private sealed class RoutingStubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        public Uri? LastUri { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri;
            LastBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return await responder(request, cancellationToken);
        }
    }

    private sealed class StubCurrentUserAccessor(int? userId, bool historyPermissionGranted) : RazorICurrentUserAccessor
    {
        public bool IsAuthenticated => userId.HasValue;
        public int? UserId => userId;
        public string? FullName => userId.HasValue ? "Ananya Shenoy" : null;
        public string? Email => userId.HasValue ? "ananya.shenoy@example.com" : null;
        public string? Role => userId.HasValue ? "Consumer" : null;
        public int? ZoneId => userId.HasValue ? 1 : null;
        public RazorClientConfigurationApiResponse? ClientConfiguration =>
            new(15, "Asia/Kolkata", "INR", "dd/MM/yyyy", "English");
        public string? ZoneName => userId.HasValue ? "Mangalore" : null;
        public string? Status => userId.HasValue ? "Active" : null;

        public Task<RazorClientConfigurationApiResponse> GetClientConfigurationAsync(
            RazorIMdmsApiClient api,
            CancellationToken cancellationToken)
            => Task.FromResult(ClientConfiguration!);

        public RazorAuthUserApiResponse? GetCurrentUser() =>
            userId.HasValue
                ? new RazorAuthUserApiResponse(
                    userId.Value,
                    "Ananya Shenoy",
                    "ananya.shenoy@example.com",
                    "Consumer",
                    1,
                    "Mangalore",
                    "Active",
                    EffectivePermissions: new Dictionary<string, bool>
                    {
                        ["payments.history.view"] = historyPermissionGranted,
                        ["payments.pay"] = true,
                        ["payments.receipt.download"] = true,
                        ["reports.export"] = true,
                    })
                : null;

        public RazorUserApiResponse? ToUserApiResponse() =>
            userId.HasValue
                ? new RazorUserApiResponse(userId.Value, "Ananya Shenoy", "ananya.shenoy@example.com", "+919845000001", "Consumer", "Active", 1, DateTime.UtcNow)
                : null;
    }

    private sealed class PassthroughLocalizer : IStringLocalizer<RazorSharedResource>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] =>
            new(name, $"{name}:{string.Join(",", arguments)}");
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private sealed class StubBillsUrlHelper(ActionContext actionContext) : IUrlHelper
    {
        public ActionContext ActionContext { get; } = actionContext;
        public string? Action(UrlActionContext actionContext)
        {
            if (actionContext.Values is null) return $"/user/{actionContext.Action?.ToLowerInvariant()}";
            var dict = new RouteValueDictionary(actionContext.Values);
            if (dict.TryGetValue("paymentTransactionId", out var txId) && txId is not null)
            {
                return $"/user/payments/{txId}/receipt";
            }
            if (dict.TryGetValue("tab", out var tab) && tab is not null)
            {
                return $"/user/bills?tab={tab}";
            }
            return $"/user/{actionContext.Action?.ToLowerInvariant()}";
        }
        public string? Content(string? contentPath) => contentPath;
        public bool IsLocalUrl(string? url) => true;
        public string? Link(string? routeName, object? values) => null;
        public string? RouteUrl(UrlRouteContext routeContext) => "/user/bills";
    }
}
