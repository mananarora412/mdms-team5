using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class ProfileController(IMdmsApiClient apiClient) : Controller
{
    public async Task<IActionResult> Index(int? userId, CancellationToken cancellationToken)
    {
        if (userId is null or <= 0)
        {
            ViewData["Title"] = "Profile";
            return View(new SharedProfileViewModel(
                null,
                "Select a demo identity first to preview its shared profile."));
        }

        var result = await apiClient.GetUserAsync(userId.Value, cancellationToken);
        ViewData["DemoUserId"] = result.Value?.UserId;
        ViewData["RoleNavigation"] = RoleNavigationCatalog.Create(result.Value, "profile");
        return View(new SharedProfileViewModel(result.Value, result.ErrorMessage));
    }
}
