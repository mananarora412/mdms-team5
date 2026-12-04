using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class EndUserBillsController(IMdmsApiClient apiClient) : Controller
{
    private const int DefaultPageSize = 6;
    private static readonly CultureInfo IndianCulture = CultureInfo.GetCultureInfo("en-IN");

    [HttpGet("/user/bills")]
    public async Task<IActionResult> Bills(
        int? userId,
        string? status = null,
        int page = 1,
        string? sortBy = null,
        string? sortDir = null,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Bills & Payments";

        var normalizedStatus = NormalizeStatus(status);
        var normalizedSortBy = NormalizeSortBy(sortBy);
        var normalizedSortDir = NormalizeSortDir(sortDir);
        var currentPage = Math.Max(1, page);

        if (userId is <= 0)
        {
            return View(BuildErrorModel(
                normalizedStatus,
                normalizedSortBy,
                normalizedSortDir,
                currentPage,
                "Choose a valid consumer identity to view bills."));
        }

        UserApiResponse? demoUser;
        PagedApiResponse<BillListItemApiResponse>? pagedBills;
        string? billsError = null;

        if (userId is > 0)
        {
            var userTask = apiClient.GetUserAsync(userId.Value, cancellationToken);
            var billsTask = apiClient.GetBillsPagedAsync(
                new BillPagedApiQuery
                {
                    UserId = userId.Value,
                    Page = currentPage,
                    PageSize = DefaultPageSize,
                    Status = normalizedStatus == "All" ? null : normalizedStatus,
                    SortBy = normalizedSortBy,
                    SortDir = normalizedSortDir,
                },
                cancellationToken);

            await Task.WhenAll(userTask, billsTask);
            var userResult = await userTask;
            var billsResult = await billsTask;

            demoUser = userResult.Value;
            pagedBills = billsResult.Value;
            if (!billsResult.IsSuccess)
            {
                billsError = billsResult.ErrorMessage;
            }

            if (!userResult.IsSuccess && demoUser is null)
            {
                return View(BuildErrorModel(
                    normalizedStatus,
                    normalizedSortBy,
                    normalizedSortDir,
                    currentPage,
                    billsError ?? userResult.ErrorMessage ?? "The requested consumer identity was not found."));
            }
        }
        else
        {
            var usersResult = await apiClient.GetUsersAsync(cancellationToken);
            if (!usersResult.IsSuccess)
            {
                return View(BuildErrorModel(
                    normalizedStatus,
                    normalizedSortBy,
                    normalizedSortDir,
                    currentPage,
                    usersResult.ErrorMessage ?? "Demo consumer identities could not be loaded."));
            }

            demoUser = (usersResult.Value ?? [])
                .Where(u => string.Equals(u.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(u => string.Equals(u.Status, "Active", StringComparison.OrdinalIgnoreCase))
                .ThenBy(u => u.UserId)
                .FirstOrDefault();

            if (demoUser is null)
            {
                return View(BuildErrorModel(
                    normalizedStatus,
                    normalizedSortBy,
                    normalizedSortDir,
                    currentPage,
                    "No consumer identities are available to preview."));
            }

            var billsResult = await apiClient.GetBillsPagedAsync(
                new BillPagedApiQuery
                {
                    UserId = demoUser.UserId,
                    Page = currentPage,
                    PageSize = DefaultPageSize,
                    Status = normalizedStatus == "All" ? null : normalizedStatus,
                    SortBy = normalizedSortBy,
                    SortDir = normalizedSortDir,
                },
                cancellationToken);

            pagedBills = billsResult.Value;
            if (!billsResult.IsSuccess)
            {
                billsError = billsResult.ErrorMessage;
            }
        }

        if (demoUser is null)
        {
            return View(BuildErrorModel(
                normalizedStatus,
                normalizedSortBy,
                normalizedSortDir,
                currentPage,
                "The requested consumer identity was not found."));
        }

        if (!string.Equals(demoUser.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
        {
            var nonConsumerNav = RoleNavigationCatalog.Create(demoUser, "bills");
            ViewData["DemoUserId"] = demoUser.UserId;
            ViewData["RoleNavigation"] = nonConsumerNav;
            return View(BuildErrorModel(
                normalizedStatus,
                normalizedSortBy,
                normalizedSortDir,
                currentPage,
                "Bills & Payments is available only for Consumer demo identities.",
                demoUser.UserId,
                nonConsumerNav));
        }

        var navigation = RoleNavigationCatalog.Create(demoUser, "bills");
        ViewData["DemoUserId"] = demoUser.UserId;
        ViewData["RoleNavigation"] = navigation;

        var header = new PageHeaderViewModel(
            Title: "Bills & Payments",
            Subtitle: $"Monthly electricity statements and payment history for {demoUser.FullName}.",
            Eyebrow: navigation?.RoleLabel ?? "End-user",
            ActionLabel: "Back to dashboard",
            ActionUrl: Url.Action("Dashboard", "EndUserDashboard", new { userId = demoUser.UserId }));

        if (billsError is not null || pagedBills is null)
        {
            return View(new EndUserBillsViewModel
            {
                UserId = demoUser.UserId,
                CustomerName = demoUser.FullName,
                SelectedStatus = normalizedStatus,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortDir,
                Page = currentPage,
                PageSize = DefaultPageSize,
                Header = header,
                StatusOptions = BuildStatusOptions(normalizedStatus),
                ErrorMessage = billsError ?? "Bills could not be loaded.",
                Navigation = navigation,
            });
        }

        var columns = BuildColumns(demoUser.UserId, normalizedStatus, normalizedSortBy, normalizedSortDir);
        var rows = pagedBills.Items
            .Select(bill => new EndUserBillRowViewModel(
                BillId: bill.BillId,
                BillingMonthLabel: bill.BillingMonth.ToString("MMMM yyyy", IndianCulture),
                UnitsLabel: $"{bill.TotalConsumptionKwh.ToString("N2", IndianCulture)} kWh",
                AmountLabel: $"₹{bill.TotalAmount.ToString("N2", IndianCulture)}",
                DueDateLabel: bill.DueDate.ToString("dd MMM yyyy", IndianCulture),
                PaidOnLabel: bill.PaidOn is DateOnly paidOn ? paidOn.ToString("dd MMM yyyy", IndianCulture) : null,
                Status: new StatusBadgeViewModel(bill.Status),
                IsPayable: !string.Equals(bill.Status, "Paid", StringComparison.OrdinalIgnoreCase),
                ViewUrl: $"/user/bills/{bill.BillId}?userId={demoUser.UserId}"))
            .ToArray();

        var pagination = BuildPagination(
            demoUser.UserId,
            normalizedStatus,
            normalizedSortBy,
            normalizedSortDir,
            pagedBills);

        return View(new EndUserBillsViewModel
        {
            UserId = demoUser.UserId,
            CustomerName = demoUser.FullName,
            SelectedStatus = normalizedStatus,
            SortBy = normalizedSortBy,
            SortDir = normalizedSortDir,
            Page = pagedBills.Page,
            PageSize = pagedBills.PageSize,
            TotalCount = pagedBills.TotalCount,
            TotalPages = pagedBills.TotalPages,
            Header = header,
            StatusOptions = BuildStatusOptions(normalizedStatus),
            Columns = columns,
            Rows = rows,
            Pagination = pagination,
            Navigation = navigation,
        });
    }

    [HttpGet("/user/bills/{billId:int}")]
    public async Task<IActionResult> BillDetails(
        int billId,
        int? userId,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Bill Details";

        if (userId is <= 0)
        {
            return View(new EndUserBillDetailsViewModel
            {
                BillId = billId,
                ErrorMessage = "Choose a valid consumer identity to view bill details.",
                BackToBillsUrl = Url.Action("Index", "Home") ?? "/",
            });
        }

        UserApiResponse? demoUser;
        ApiReadResult<BillDetailApiResponse> billResult;

        if (userId is > 0)
        {
            var userTask = apiClient.GetUserAsync(userId.Value, cancellationToken);
            var billTask = billId > 0
                ? apiClient.GetBillDetailsAsync(billId, userId.Value, cancellationToken: cancellationToken)
                : Task.FromResult(ApiReadResult<BillDetailApiResponse>.Failure("The requested demo record was not found."));

            await Task.WhenAll(userTask, billTask);
            var userResult = await userTask;
            demoUser = userResult.Value;
            billResult = await billTask;

            if (!userResult.IsSuccess && demoUser is null)
            {
                return View(new EndUserBillDetailsViewModel
                {
                    BillId = billId,
                    ErrorMessage = billResult.ErrorMessage ?? userResult.ErrorMessage ?? "The requested consumer identity was not found.",
                    BackToBillsUrl = Url.Action("Index", "Home") ?? "/",
                });
            }
        }
        else
        {
            var usersResult = await apiClient.GetUsersAsync(cancellationToken);
            if (!usersResult.IsSuccess)
            {
                return View(new EndUserBillDetailsViewModel
                {
                    BillId = billId,
                    ErrorMessage = usersResult.ErrorMessage ?? "Demo consumer identities could not be loaded.",
                    BackToBillsUrl = Url.Action("Index", "Home") ?? "/",
                });
            }

            demoUser = (usersResult.Value ?? [])
                .Where(u => string.Equals(u.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(u => string.Equals(u.Status, "Active", StringComparison.OrdinalIgnoreCase))
                .ThenBy(u => u.UserId)
                .FirstOrDefault();

            if (demoUser is null)
            {
                return View(new EndUserBillDetailsViewModel
                {
                    BillId = billId,
                    ErrorMessage = "No consumer identities are available to preview.",
                    BackToBillsUrl = Url.Action("Index", "Home") ?? "/",
                });
            }

            billResult = billId > 0
                ? await apiClient.GetBillDetailsAsync(billId, demoUser.UserId, cancellationToken: cancellationToken)
                : ApiReadResult<BillDetailApiResponse>.Failure("The requested demo record was not found.");
        }

        if (demoUser is null)
        {
            return View(new EndUserBillDetailsViewModel
            {
                BillId = billId,
                ErrorMessage = "The requested consumer identity was not found.",
                BackToBillsUrl = Url.Action("Index", "Home") ?? "/",
            });
        }

        var navigation = RoleNavigationCatalog.Create(demoUser, "bills");
        ViewData["DemoUserId"] = demoUser.UserId;
        ViewData["RoleNavigation"] = navigation;

        var backUrl = Url.Action("Bills", "EndUserBills", new { userId = demoUser.UserId }) ?? "/user/bills";

        if (!string.Equals(demoUser.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
        {
            return View(new EndUserBillDetailsViewModel
            {
                UserId = demoUser.UserId,
                BillId = billId,
                BackToBillsUrl = backUrl,
                ErrorMessage = "Bill details are available only for Consumer demo identities.",
                Navigation = navigation,
            });
        }

        if (!billResult.IsSuccess || billResult.Value is null)
        {
            var notFound = billId <= 0 ||
                (billResult.ErrorMessage?.Contains("not found", StringComparison.OrdinalIgnoreCase) ?? false);

            return View(new EndUserBillDetailsViewModel
            {
                UserId = demoUser.UserId,
                BillId = billId,
                BackToBillsUrl = backUrl,
                IsNotFound = notFound,
                ErrorMessage = notFound ? null : (billResult.ErrorMessage ?? "Bill details could not be loaded."),
                Navigation = navigation,
            });
        }

        var detail = billResult.Value;
        var currencyPrefix = string.Equals(detail.Currency, "INR", StringComparison.OrdinalIgnoreCase)
            ? "₹"
            : $"{detail.Currency} ";

        var dailyCostSubtotal = detail.BillDays.Sum(d => d.Cost);
        var billDays = detail.BillDays
            .Select(day => new EndUserBillDayRowViewModel(
                BillDayId: day.BillDayId,
                ReadingDateLabel: day.ReadingDate.ToString("dd MMM yyyy", IndianCulture),
                MeterReadingLabel: $"{day.MeterReading.ToString("N2", IndianCulture)} kWh",
                ConsumptionLabel: $"{day.Consumption.ToString("N2", IndianCulture)} kWh",
                CostLabel: $"{currencyPrefix}{day.Cost.ToString("N2", IndianCulture)}"))
            .ToArray();

        return View(new EndUserBillDetailsViewModel
        {
            UserId = demoUser.UserId,
            BillId = detail.BillId,
            CustomerName = detail.CustomerName,
            CustomerEmail = detail.CustomerEmail,
            CustomerPhone = detail.CustomerPhone,
            ZoneName = detail.ZoneName,
            BillingMonthLabel = detail.BillingMonth.ToString("MMMM yyyy", IndianCulture),
            TotalAmountLabel = $"{currencyPrefix}{detail.TotalAmount.ToString("N2", IndianCulture)}",
            DailyCostSubtotalLabel = $"{currencyPrefix}{dailyCostSubtotal.ToString("N2", IndianCulture)}",
            TotalConsumptionLabel = $"{detail.TotalConsumptionKwh.ToString("N2", IndianCulture)} kWh",
            DueDateLabel = detail.DueDate.ToString("dd MMM yyyy", IndianCulture),
            PaidOnLabel = detail.PaidOn is DateOnly paidOn ? paidOn.ToString("dd MMM yyyy", IndianCulture) : null,
            Status = new StatusBadgeViewModel(detail.Status),
            MeterNumbers = detail.MeterNumbers,
            BillDays = billDays,
            BackToBillsUrl = backUrl,
            Navigation = navigation,
        });
    }

    private IReadOnlyList<EndUserBillColumnViewModel> BuildColumns(
        int userId,
        string status,
        string activeSortBy,
        string activeSortDir)
    {
        EndUserBillColumnViewModel MakeCol(string key, string label, string align = "left")
        {
            var isCurrent = string.Equals(activeSortBy, key, StringComparison.OrdinalIgnoreCase);
            var nextDir = isCurrent && string.Equals(activeSortDir, "desc", StringComparison.OrdinalIgnoreCase)
                ? "asc"
                : "desc";
            var url = BuildBillsUrl(userId, status, page: 1, sortBy: key, sortDir: nextDir);
            return new EndUserBillColumnViewModel(
                key,
                label,
                url,
                isCurrent ? activeSortDir : null,
                align);
        }

        return
        [
            MakeCol("billingMonth", "Billing month"),
            new("units", "Units", string.Empty, null, "right"),
            MakeCol("totalAmount", "Amount", "right"),
            MakeCol("dueDate", "Due date"),
            MakeCol("status", "Status", "center"),
        ];
    }

    private PaginationViewModel? BuildPagination(
        int userId,
        string status,
        string sortBy,
        string sortDir,
        PagedApiResponse<BillListItemApiResponse> paged)
    {
        if (paged.TotalPages <= 0)
        {
            return null;
        }

        var links = Enumerable.Range(1, paged.TotalPages)
            .Select(p => new PaginationLinkViewModel(
                Page: p,
                Url: BuildBillsUrl(userId, status, p, sortBy, sortDir),
                IsCurrent: p == paged.Page))
            .ToArray();

        return new PaginationViewModel(
            CurrentPage: paged.Page,
            PageSize: paged.PageSize,
            TotalRecords: paged.TotalCount,
            Links: links,
            PreviousUrl: paged.HasPrevious ? BuildBillsUrl(userId, status, paged.Page - 1, sortBy, sortDir) : null,
            NextUrl: paged.HasNext ? BuildBillsUrl(userId, status, paged.Page + 1, sortBy, sortDir) : null);
    }

    private string BuildBillsUrl(int userId, string status, int page, string sortBy, string sortDir)
        => Url.Action("Bills", "EndUserBills", new
        {
            userId,
            status = status == "All" ? null : status,
            page,
            sortBy,
            sortDir,
        }) ?? $"/user/bills?userId={userId}&page={page}";

    private static IReadOnlyList<SelectOptionViewModel> BuildStatusOptions(string selectedStatus) =>
    [
        new("All", "All bills", selectedStatus == "All"),
        new("Pending", "Pending", selectedStatus == "Pending"),
        new("Paid", "Paid", selectedStatus == "Paid"),
        new("Overdue", "Overdue", selectedStatus == "Overdue"),
    ];

    private static EndUserBillsViewModel BuildErrorModel(
        string status,
        string sortBy,
        string sortDir,
        int page,
        string errorMessage,
        int? userId = null,
        RoleNavigationViewModel? navigation = null) =>
        new()
        {
            UserId = userId,
            SelectedStatus = status,
            SortBy = sortBy,
            SortDir = sortDir,
            Page = page,
            PageSize = DefaultPageSize,
            StatusOptions = BuildStatusOptions(status),
            ErrorMessage = errorMessage,
            Navigation = navigation,
        };

    private static string NormalizeStatus(string? status) =>
        status?.Trim().ToLowerInvariant() switch
        {
            "pending" => "Pending",
            "paid" => "Paid",
            "overdue" => "Overdue",
            _ => "All",
        };

    private static string NormalizeSortBy(string? sortBy) =>
        sortBy?.Trim().ToLowerInvariant() switch
        {
            "totalamount" => "totalAmount",
            "duedate" => "dueDate",
            "status" => "status",
            _ => "billingMonth",
        };

    private static string NormalizeSortDir(string? sortDir) =>
        string.Equals(sortDir?.Trim(), "asc", StringComparison.OrdinalIgnoreCase)
            ? "asc"
            : "desc";
}
