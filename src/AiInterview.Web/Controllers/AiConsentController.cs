using System.Security.Claims;
using AiInterview.Domain.Entities;
using AiInterview.Web.Services;
using AiInterview.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AiInterview.Web.Controllers;

[Authorize(Roles = Roles.Student), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AiConsentController(AiConsentService consent) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> Index(string? returnUrl, CancellationToken ct) => await Page(returnUrl, false, ct);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(string? provider, string? returnUrl, CancellationToken ct)
    {
        if (!await consent.GrantAsync(UserId, provider, ct)) return await Page(returnUrl, true, ct);
        TempData["Message"] = "Đã ghi nhận đồng ý. Bạn có thể tiếp tục.";
        return LocalRedirect(Local(returnUrl));
    }

    private async Task<IActionResult> Page(string? returnUrl, bool providerChanged, CancellationToken ct)
    {
        var state = await consent.StateAsync(UserId, ct);
        return View(nameof(Index), new AiConsentPageModel(state.Provider, state.PreviousProvider, Local(returnUrl), providerChanged));
    }

    private string Local(string? url) => Url.IsLocalUrl(url) ? url! : "/Dashboard";
}
