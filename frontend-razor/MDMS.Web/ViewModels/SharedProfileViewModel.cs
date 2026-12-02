using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed record SharedProfileViewModel(
    UserApiResponse? Identity,
    string? ErrorMessage);
