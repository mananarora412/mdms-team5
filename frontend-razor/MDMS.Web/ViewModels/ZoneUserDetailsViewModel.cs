using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class ZoneUserDetailsViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? ZoneScopeError { get; init; }
    public string? CustomerError { get; init; }
    public bool IsNotFound { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Customer Details");
    public string BackToUsersUrl { get; init; } = "#";
    public UserDetailApiResponse? Customer { get; init; }
    public IReadOnlyList<StatCardViewModel> SummaryCards { get; init; } = [];
    public DataTableViewModel MetersTable { get; init; } = new();
}
