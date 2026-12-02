using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed record EnterprisePlaceholderViewModel(
    UserApiResponse? Identity,
    string? ErrorMessage,
    string PageTitle,
    string ActiveKey,
    string RouteDescription,
    string ApiDependencies,
    int? ZoneId = null);
