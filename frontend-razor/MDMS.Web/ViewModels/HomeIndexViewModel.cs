using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class HomeIndexViewModel
{
    public IReadOnlyList<ZoneApiResponse> Zones { get; init; } = [];

    public IReadOnlyList<DemoIdentityOptionViewModel> DemoIdentities { get; init; } = [];

    public string? ZoneError { get; init; }

    public string? IdentityError { get; init; }
}

public sealed record DemoIdentityOptionViewModel(
    int UserId,
    string FullName,
    string Email,
    string Role,
    int? ZoneId,
    string? ZoneName)
{
    public string RoleLabel => Role switch
    {
        "Consumer" => "End-user",
        "ZoneAdmin" => "Zone Admin",
        "EnterpriseAdmin" => "Enterprise Admin",
        _ => Role,
    };
}
