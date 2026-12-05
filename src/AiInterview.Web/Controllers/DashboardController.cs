using System.Security.Claims;
using AiInterview.Domain.Entities;
using AiInterview.Web.Services;
using AiInterview.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AiInterview.Web.Controllers;

[Authorize(Roles = Roles.Student)]
public sealed class DashboardController(DashboardService dashboard, AiConsentService consent) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> Index(int? positionId, InterviewLanguage? language, InterviewLevel? level, CancellationToken ct)
    {
        var model = await dashboard.IndexAsync(UserId, positionId, language, level, ct);
        model.Ai = await consent.StateAsync(UserId, ct);
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> History([Bind("PositionId,Language,Status,From,To,Page")] HistoryModel input, CancellationToken ct)
    {
        if (input.From > input.To) { ModelState.AddModelError("", "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc."); input.From = null; input.To = null; }
        return View(await dashboard.HistoryAsync(UserId, input, ct));
    }
}
