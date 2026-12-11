using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using AiInterview.Application.Interfaces;
using AiInterview.Domain.Entities;
using AiInterview.Infrastructure.AI;
using AiInterview.Infrastructure.Persistence;
using AiInterview.Web.Services;
using AiInterview.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.EntityFrameworkCore;

namespace AiInterview.Web.Controllers;

[Authorize]
public sealed class InterviewsController(InterviewService interviews, AppDbContext db, IAiService ai, AiConsentService consent) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> Create(int? assignmentId, string? focusSkills, int? cvProfileId, int? jobDescriptionId, InterviewKind? kind, CancellationToken ct)
    {
        if (assignmentId is null && (cvProfileId is not null || kind is { } legacy && InterviewService.UsesCvPage(legacy))) return RedirectToAction(nameof(Cv), new { cvProfileId });
        var model = new CreateInterviewModel { AssignmentId = assignmentId, FocusSkills = focusSkills ?? "", JobDescriptionId = jobDescriptionId, Kind = kind is not null && Enum.IsDefined(kind.Value) ? kind.Value : InterviewKind.Technical };
        try
        {
            await interviews.PopulateAsync(model, UserId, ct);
            if (InterviewService.UsesCvPage(model.Kind)) return RedirectToAction(nameof(Cv), new { assignmentId });
        }
        catch (KeyNotFoundException) { return NotFound(); }
        model.Ai = await consent.StateAsync(UserId, ct);
        return View(model);
    }
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> Create(CreateInterviewModel model, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { var id = await interviews.CreateAsync(UserId, model, ct); return RedirectToAction(nameof(Room), new { id }); }
            catch (AiServiceException ex) when (ex.Code == "consent_required") { }
            catch (InvalidOperationException ex) { ModelState.AddModelError("", ex.Message); }
        }
        return await CreateViewAsync(model, ct);
    }
    private async Task<IActionResult> CreateViewAsync(CreateInterviewModel model, CancellationToken ct)
    {
        await interviews.PopulateAsync(model, UserId, ct);
        model.Ai = await consent.StateAsync(UserId, ct);
        return View(nameof(Create), model);
    }
    [Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> Cv(int? cvProfileId, int? assignmentId, CancellationToken ct)
    {
        var model = new CvInterviewModel { CvProfileId = cvProfileId ?? 0, AssignmentId = assignmentId };
        try { await interviews.PopulateCvAsync(model, UserId, ct); }
        catch (KeyNotFoundException) { return NotFound(); }
        if (assignmentId is not null && !InterviewService.UsesCvPage(model.Kind)) return RedirectToAction(nameof(Create), new { assignmentId });
        model.Ai = await consent.StateAsync(UserId, ct);
        return View(model);
    }
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> Cv(CvInterviewModel model, CancellationToken ct)
    {
        var (status, message, code, actionUrl, actionText) = (400, ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(), (string?)null, (string?)null, (string?)null);
        if (ModelState.IsValid)
        {
            try { return RedirectToAction(nameof(Room), new { id = await interviews.CreateCvAsync(UserId, model, ct) }); }
            catch (KeyNotFoundException) { return NotFound(); }
            catch (AiServiceException ex)
            {
                (status, code) = (409, ex.Code);
                message = ex.Code is "consent_required" or "system_quota_daily" or "system_quota_monthly" or "system_disabled" or "not_configured" or "rate_limit" or "system_concurrency" or "email_unconfirmed"
                    ? ex.Message : "Chưa phân tích được CV nên chưa tạo buổi. CV và lựa chọn vẫn được giữ; hãy thử lại.";
                (actionUrl, actionText) = ex.Code switch
                {
                    "consent_required" => (Url.Action("Index", "AiConsent", new { returnUrl = Url.Action(nameof(Cv), new { cvProfileId = model.CvProfileId, assignmentId = model.AssignmentId }) }), "Đọc và đồng ý (mở tab mới)"),
                    "email_unconfirmed" => ("/Account/CheckEmail", "Xác nhận email"),
                    _ => (null, null)
                };
            }
            catch (InvalidOperationException ex) { message = ex.Message; }
            if (code != "consent_required") ModelState.AddModelError("", message!);
        }
        if (SafeHttpError.WantsJson(HttpContext)) return StatusCode(status, new { message, code, actionUrl, actionText, newTab = code == "consent_required" });
        try { await interviews.PopulateCvAsync(model, UserId, ct); }
        catch (KeyNotFoundException) { return NotFound(); }
        model.Ai = await consent.StateAsync(UserId, ct);
        return View(model);
    }
    [Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> Room(Guid id, CancellationToken ct)
    {
        var session = await interviews.GetOwnedAsync(UserId, id, ct);
        if (session.Status == SessionStatus.Completed) return RedirectToAction(nameof(Report), new { id });
        return View(new RoomModel { Session = session, Ai = await consent.StateAsync(UserId, ct) });
    }
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Student)]
    public async Task Stream(Guid id, string operation, CancellationToken ct)
    {
        Response.ContentType = "text/event-stream"; Response.Headers.CacheControl = "no-cache, no-store"; Response.Headers["X-Accel-Buffering"] = "no";
        async Task Send(string name, object value)
        {
            await Response.WriteAsync($"event: {name}\ndata: {JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web))}\n\n", ct);
            await Response.Body.FlushAsync(ct);
        }
        try
        {
            if (operation == "evaluate")
            {
                await interviews.EvaluateAsync(UserId, id, text => Send("status", new { text }), ct);
                await Send("complete", new { reportUrl = Url.Action(nameof(Report), new { id }) });
            }
            else if (operation == "question")
            {
                await Send("status", new { text = "AI đang nghĩ…" });
                var turn = await interviews.GenerateNextAsync(UserId, id, chunk => Send(chunk.Length == 0 ? "reset" : "delta", new { text = chunk }), ct);
                if (turn is null) await Send("ready", new { text = "Bạn đã hoàn tất các câu hỏi. Hãy xem báo cáo." });
                else await Send("question", new { turn.Id, turn.Question, turn.SequenceNumber, turn.MainQuestionNumber, turn.FollowUpDepth, turn.IsCoding, turn.CodeLanguage, turn.CvEvidence, answer = turn.DraftAnswer ?? "" });
            }
            else await Send("error", new { message = "Thao tác không hợp lệ." });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (AiServiceException ex) { await Send("error", new { message = ex.Message, code = ex.Code,
            retryAfterSeconds = ex.Code is "quota" or "rate_limit" or "system_concurrency" ? 60 : 0 }); }
        catch (KeyNotFoundException) { await Send("error", new { message = "Không tìm thấy buổi phỏng vấn." }); }
        catch (InvalidOperationException ex) { await Send("error", new { message = ex.Message }); }
        catch (Exception) { await Send("error", new { message = "Chưa thể hoàn tất xử lý. Dữ liệu đã lưu được giữ lại, hãy thử lại.", code = "server_error" }); }
    }
    [Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> Speech(Guid id, Guid turnId, CancellationToken ct)
    {
        var turn = await db.Turns.Where(t => t.Id == turnId && t.SessionId == id && t.Session.StudentId == UserId)
            .Select(t => new { t.Question, t.Session.Language }).SingleOrDefaultAsync(ct);
        if (turn is null || !ai.IsConfigured) return NotFound();
        if (!await consent.HasAsync(UserId, ct)) { var required = consent.Required(); return StatusCode(403, new { message = required.Message, code = required.Code }); }
        var vieNeu = HttpContext.RequestServices.GetService<VieNeuSpeechService>();
        if (Request.Headers["X-Speech-Prefetch"] == "1" && vieNeu is { IsAvailable: true }) return NoContent();
        var cache = HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
        var gemini = ai.Provider.Split(", ").Contains("Gemini") && HttpContext.RequestServices.GetService<GeminiAiService>() is { IsConfigured: true } configured ? configured : null;
        var key = $"speech:{turnId}";
        var user = UserId;
        var text = Regex.Replace(turn.Question, @"```[\s\S]*?(```|$)", " ");
        var expiry = new MemoryCacheEntryOptions { SlidingExpiration = TimeSpan.FromHours(2) };
        void Release(Task<byte[]> task) { lock (cache) if (cache.Get<Task<byte[]>>(key) == task) cache.Remove(key); }
        while (true)
        {
            var claim = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            Task<byte[]> speaking;
            lock (cache) speaking = cache.Get<Task<byte[]>>(key) ?? cache.Set(key, claim.Task, expiry);
            if (speaking == claim.Task)
            {
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    if (vieNeu is not null) timeout.CancelAfter(vieNeu.Timeout);
                    using var response = vieNeu is null ? null : await vieNeu.OpenAsync(text, turn.Language, ct);
                    if (response is not null)
                    {
                        const int cacheLimit = 8 << 20;
                        Response.ContentType = "audio/wav";
                        Response.Headers["X-Speech-Source"] = "vieneu";
                        Response.Headers.CacheControl = "no-store";
                        using var copy = new MemoryStream();
                        try
                        {
                            await using var body = await response.Content.ReadAsStreamAsync(timeout.Token);
                            var buffer = new byte[16384];
                            for (int read; (read = await body.ReadAsync(buffer, timeout.Token)) > 0;)
                            {
                                await Response.Body.WriteAsync(buffer.AsMemory(0, read), ct);
                                await Response.Body.FlushAsync(ct);
                                if (copy.Length <= cacheLimit) copy.Write(buffer, 0, read);
                            }
                        }
                        catch (Exception error) when (error is HttpRequestException or IOException || error is OperationCanceledException && !ct.IsCancellationRequested) { return new EmptyResult(); }
                        var streamed = copy.ToArray();
                        if (streamed.Length <= cacheLimit && VieNeuSpeechService.TryFixWavHeader(streamed)) claim.SetResult(streamed);
                        return new EmptyResult();
                    }
                    if (gemini is null) return NotFound();
                    Response.Headers["X-Speech-Source"] = "gemini";
                    lock (cache) speaking = cache.Set(key, gemini.SpeakAsync(user, id, text, CancellationToken.None), expiry);
                }
                finally { if (!claim.Task.IsCompletedSuccessfully) { Release(claim.Task); claim.TrySetCanceled(); } }
            }
            try
            {
                var audio = await speaking.WaitAsync(ct);
                Response.Headers.CacheControl = "private, max-age=86400";
                return File(audio, "audio/wav");
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { Release(speaking); }
            catch (AiServiceException ex)
            {
                Release(speaking);
                if (ex.Code is "quota" or "rate_limit" or "system_concurrency") Response.Headers.RetryAfter = "20";
                return StatusCode(503, new { message = ex.Message, code = ex.Code });
            }
        }
    }
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> Answer(Guid id, [FromBody] SubmitAnswerModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(new { message = "Câu trả lời hoặc dữ liệu giọng nói không hợp lệ." });
        try { await interviews.AnswerAsync(UserId, id, model, ct); return Ok(new { saved = true }); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> Draft(Guid id, [FromBody] DraftAnswerModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest();
        await interviews.DraftAsync(UserId, id, model, ct); return Ok(new { saved = true });
    }
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> End(Guid id, CancellationToken ct)
    {
        try { await interviews.EndAsync(UserId, id, ct); return Ok(new { saved = true }); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
    }
    public async Task<IActionResult> Report(Guid id, CancellationToken ct)
    {
        var isLecturer = User.IsInRole(Roles.Lecturer);
        // Authorize with a scalar projection before loading turns, snapshots and evaluations.
        var owner = await db.Sessions.Where(s => s.Id == id && (s.StudentId == UserId || isLecturer &&
            (db.Classes.Any(c => c.LecturerId == UserId && c.Members.Any(m => m.StudentId == s.StudentId))
                || db.AssignmentSubmissions.Any(x => x.SessionId == s.Id && x.Assignment.Class.LecturerId == UserId))))
            .Select(s => s.StudentId).SingleOrDefaultAsync(ct);
        if (owner is null) return NotFound();
        // Repeat the predicate on the full read so revoking membership between reads is safe.
        var session = await interviews.FullSessions().AsNoTracking().SingleOrDefaultAsync(s => s.Id == id &&
            (s.StudentId == UserId || isLecturer && (db.Classes.Any(c => c.LecturerId == UserId && c.Members.Any(m => m.StudentId == s.StudentId))
                || db.AssignmentSubmissions.Any(x => x.SessionId == s.Id && x.Assignment.Class.LecturerId == UserId))), ct);
        if (session is null) return NotFound();
        if (session.Evaluation is null)
        {
            if (session.StudentId == UserId) return RedirectToAction(nameof(Room), new { id });
            return View("NotEvaluated", session);
        }
        var comments = db.LecturerComments.Where(c => c.SessionId == id);
        if (session.StudentId != UserId)
        {
            comments = comments.Where(c => db.Classes.Any(k => k.Id == c.ClassId && k.LecturerId == UserId));
            session.Turns.ForEach(t => t.CvEvidence = null);
        }
        var progress = session.StudentId == UserId || isLecturer && await db.Classes.AnyAsync(c => c.LecturerId == UserId && c.Members.Any(m => m.StudentId == session.StudentId), ct);
        return View(new ReportModel
        {
            Session = session, Usage = session.StudentId == UserId ? await db.AiRequestLogs.Where(x => x.SessionId == id).ToListAsync(ct) : [], Comments = await comments.OrderBy(c => c.CreatedAt).ToListAsync(ct), WeakQuestions = await WeakQuestionsAsync(id, ct),
            Progress = progress ? await ProgressService.CompareAsync(db, id, null, ct) : null,
            Weak = progress ? await ProgressService.WeakStatsAsync(db, session.StudentId, ct) : null
        });
    }
    [Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> Replay(Guid id, CancellationToken ct) =>
        View(new ReportModel { Session = await interviews.GetOwnedAsync(UserId, id, ct), WeakQuestions = await WeakQuestionsAsync(id, ct) });
    private Task<Dictionary<Guid, WeakQuestion>> WeakQuestionsAsync(Guid sessionId, CancellationToken ct) =>
        db.WeakQuestions.AsNoTracking().Where(w => w.StudentId == UserId && w.SourceTurn!.SessionId == sessionId).ToDictionaryAsync(w => w.SourceTurnId!.Value, ct);
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> Mark(Guid id, MarkTurnModel model, CancellationToken ct)
    {
        try { await interviews.MarkAsync(UserId, id, model, ct); }
        catch (KeyNotFoundException) { return NotFound(); }
        TempData["Message"] = "Đã lưu đánh dấu.";
        return RedirectToAction(nameof(Replay), new { id });
    }
    [Authorize(Roles = Roles.Student)]
    public async Task<IActionResult> Compare(Guid id, int? round, CancellationToken ct)
    {
        if (!await db.Sessions.AnyAsync(s => s.Id == id && s.StudentId == UserId, ct)) return NotFound();
        try { return View(await ProgressService.CompareAsync(db, id, round, ct)); }
        catch (KeyNotFoundException) { return NotFound(); }
    }
}
