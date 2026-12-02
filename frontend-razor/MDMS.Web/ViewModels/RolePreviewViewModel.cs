using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed record RolePreviewViewModel(
    UserApiResponse? Identity,
    string? ErrorMessage,
    RoleNavigationViewModel? Navigation);
