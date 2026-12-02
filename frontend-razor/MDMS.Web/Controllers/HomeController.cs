using System.Diagnostics;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MDMS.Web.Controllers;

public sealed class HomeController(IOptions<ApiSettings> apiSettings) : Controller
{
    public IActionResult Index()
    {
        ViewData["ApiBaseUrl"] = apiSettings.Value.BaseUrl;
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel
        {
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
        });
    }
}
