using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MDMS.Web.Services.Auth;

namespace MDMS.Web.Controllers;

[Authorize]
[Route("permissions")]
public sealed class PermissionsController(ICurrentUserAccessor currentUser) : Controller
{
    [HttpGet("current")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Current()
    {
        return Json(currentUser.GetCurrentUser()?.EffectivePermissions ?? new Dictionary<string, bool>());
    }
}
