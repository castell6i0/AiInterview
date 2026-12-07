using System.Security.Claims;
using AiInterview.Application.Interfaces;
using AiInterview.Domain.Entities;
using AiInterview.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AiInterview.Web.Controllers;

[Authorize(Roles = Roles.Student)]
public sealed class PracticeController(WeakPracticeService practice, AiConsentService consent) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, int masteredPage = 1, int sessionPage = 1, string? mode = null, CancellationToken ct = default)
    {
        var model = await practice.IndexAsync(UserId, page, masteredPage, sessionPage, mode == "session", ct);
        model.Ai = await consent.StateAsync(UserId, ct);
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Topics(string? topics, CancellationToken ct)
    {
        var list = WeakPracticeService.Topics(topics);
        if (list.Length > 0 && await practice.FirstForTopicsAsync(UserId, list, ct) is int id)
            return RedirectToAction(nameof(Question), new { id, topics = string.Join(",", list) });
        TempData["PracticeMessage"] = "Chưa có câu dưới 5 điểm nào thuộc các chủ đề này. Câu dưới 5 điểm sẽ tự vào đây sau khi buổi phỏng vấn được chấm.";
        if (list.Length > 0) TempData["PracticeTopics"] = string.Join(", ", list);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Round(Guid sessionId, CancellationToken ct)
    {
        try
        {
            var (round, id) = await practice.StartRoundAsync(UserId, sessionId, ct);
            return RedirectToAction(nameof(Question), new { id, round });
        }
        catch (KeyNotFoundException) { return NotFound(); }
    }

    [HttpGet]
    public async Task<IActionResult> Question(int id, int? attempt, string? topics, int? round, CancellationToken ct)
    {
        try { return await QuestionViewAsync(id, attempt, topics, round, null, null, ct); }
        catch (KeyNotFoundException) { return NotFound(); }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int id, int attempt, string? answer, string? topics, int? round, CancellationToken ct)
    {
        var list = WeakPracticeService.Topics(topics);
        topics = list.Length == 0 || round is not null ? null : string.Join(",", list);
        try { return RedirectToAction(nameof(Question), new { id, attempt = await practice.SubmitAsync(UserId, id, attempt, answer, round, ct), topics, round }); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (AiServiceException ex) when (ex.Code == "consent_required")
        { return RedirectToAction("Index", "AiConsent", new { returnUrl = Url.Action(nameof(Question), new { id, topics, round }) }); }
        catch (AiServiceException ex)
        {
            var message = ex.Code is "system_quota_daily" or "system_quota_monthly" or "system_disabled" or "not_configured" or "rate_limit" or "system_concurrency" or "email_unconfirmed"
                ? ex.Message : "Chưa chấm được bài. Nội dung vẫn được giữ; bấm chấm lại khi sẵn sàng.";
            return ex.Code == "email_unconfirmed" ? await ErrorAsync(409, ex.Code, message, "/Account/CheckEmail", "Xác nhận email")
                : await ErrorAsync(409, ex.Code, message);
        }
        catch (PracticeBusyException ex) { return await ErrorAsync(409, "busy", ex.Message, Url.Action(nameof(Question), new { id, topics, round }), "Tải lại trang"); }
        catch (InvalidOperationException ex) { return await ErrorAsync(400, "invalid_answer", ex.Message); }

        async Task<IActionResult> ErrorAsync(int status, string code, string message, string? actionUrl = null, string? actionText = null) =>
            SafeHttpError.WantsJson(HttpContext) ? StatusCode(status, new { message, code, actionUrl, actionText }) : await QuestionViewAsync(id, null, topics, round, answer, message, ct);
    }

    private async Task<IActionResult> QuestionViewAsync(int id, int? attempt, string? topics, int? round, string? answer, string? error, CancellationToken ct)
    {
        var model = await practice.QuestionAsync(UserId, id, attempt, WeakPracticeService.Topics(topics), round, ct);
        model.Ai = await consent.StateAsync(UserId, ct);
        model.Answer = answer ?? model.Answer;
        model.Error = error;
        return View(nameof(Question), model);
    }
}
