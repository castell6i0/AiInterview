using AiInterview.Application.Interfaces;
using AiInterview.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using AiInterview.Infrastructure.Persistence;

namespace AiInterview.Infrastructure.AI;

/// <summary>
/// Atomic reservations for the supported single-process localhost deployment. This singleton
/// holds the gate until the durable reservation is committed, never during a provider HTTP call.
/// A multi-instance deployment must replace it with a database/distributed reservation service.
/// </summary>
public sealed class AiRequestLimiter(IOptionsMonitor<AiQuotaOptions>? configured = null)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly object concurrentLock = new();
    private readonly Dictionary<string, int> activeSystemCalls = new(StringComparer.Ordinal);
    private AiQuotaOptions Policy => configured?.CurrentValue ?? new AiQuotaOptions();

    public async Task<IDisposable> AcquireAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        return new Lease(() => gate.Release());
    }

    public IDisposable EnterCall(string userId, bool systemKey)
    {
        if (!systemKey) return new Lease(() => { });
        var policy = Policy;
        if (!policy.SystemKeyEnabled) throw Disabled();
        lock (concurrentLock)
        {
            var current = activeSystemCalls.GetValueOrDefault(userId);
            if (current >= policy.SystemMaxConcurrentRequests)
                throw new AiServiceException("system_concurrency", "Đang có lượt AI khác của bạn chưa xong. Chờ lượt đó hoàn tất rồi thử lại.");
            activeSystemCalls[userId] = current + 1;
        }
        return new Lease(() =>
        {
            lock (concurrentLock)
            {
                var next = activeSystemCalls.GetValueOrDefault(userId) - 1;
                if (next <= 0) activeSystemCalls.Remove(userId); else activeSystemCalls[userId] = next;
            }
        });
    }

    public async Task<AiRequestLog> ReserveAsync(AppDbContext db, AiRequest request, string provider,
        string model, bool systemKey, int maxPerMinute, int attempt, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.UserId))
            throw new AiServiceException("authentication_required", "Hãy đăng nhập trước khi sử dụng AI.");
        using var lease = await AcquireAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var minuteAgo = now.AddMinutes(-1);
        var charged = db.AiRequestLogs.Where(x => x.UserId == request.UserId && x.Status != "cancelled_before_send");
        if (await charged.CountAsync(x => x.CreatedAt >= minuteAgo, ct) >= maxPerMinute)
            throw new AiServiceException("rate_limit", "Bạn đã đạt giới hạn lượt AI trong một phút. Chờ một phút rồi thử lại.");
        if (systemKey)
        {
            var policy = Policy; // re-read for every retry; emergency switch is not a request snapshot
            await EnsureSystemEligibilityAsync(db, request.UserId, policy, now, ct);
            var startDay = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
            var startMonth = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
            var shared = charged.Where(x => x.KeySource == "System");
            if (await shared.CountAsync(x => x.CreatedAt >= startDay, ct) >= policy.SystemRequestsPerDay)
                throw new AiServiceException("system_quota_daily", "Bạn đã dùng hết lượt AI hôm nay. Lượt mới có lúc 07:00 giờ Việt Nam.");
            if (policy.SystemRequestsPerMonth > 0 && await shared.CountAsync(x => x.CreatedAt >= startMonth, ct) >= policy.SystemRequestsPerMonth)
                throw new AiServiceException("system_quota_monthly", "Bạn đã dùng hết lượt AI tháng này. Liên hệ quản trị viên nếu cần thêm.");
        }
        var log = new AiRequestLog
        {
            UserId = request.UserId, SessionId = request.SessionId, Provider = provider, Model = model,
            KeySource = systemKey ? "System" : "Personal", Operation = request.Operation,
            Status = "reserved", AttemptNumber = attempt, CreatedAt = now
        };
        db.AiRequestLogs.Add(log);
        try { await db.SaveChangesAsync(ct); }
        catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException)
        { throw new AiServiceException("logging_unavailable", "Không thể ghi nhật ký lượt gọi AI. Vui lòng thử lại sau."); }
        return log;
    }

    public async Task MarkDispatchedAsync(AppDbContext db, AiRequestLog log, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (log.KeySource == "System")
            await EnsureSystemEligibilityAsync(db, log.UserId, Policy, DateTimeOffset.UtcNow, ct);
        log.DispatchedAt = DateTimeOffset.UtcNow;
        log.Status = "started";
        try { await db.SaveChangesAsync(ct); }
        catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException)
        { throw new AiServiceException("logging_unavailable", "Không thể ghi nhật ký lượt gọi AI. Vui lòng thử lại sau."); }
    }

    private static async Task EnsureSystemEligibilityAsync(AppDbContext db, string userId, AiQuotaOptions policy,
        DateTimeOffset now, CancellationToken ct)
    {
        if (!policy.SystemKeyEnabled) throw Disabled();
        var user = await db.Users.AsNoTracking().Where(x => x.Id == userId)
            .Select(x => new { x.EmailConfirmed, x.EmailConfirmationRequired, x.LockoutEnabled, x.LockoutEnd }).SingleOrDefaultAsync(ct);
        if (user is null) throw new AiServiceException("authentication_required", "Hãy đăng nhập trước khi sử dụng AI.");
        if (user.LockoutEnabled && user.LockoutEnd > now)
            throw new AiServiceException("account_locked", "Tài khoản đang tạm khóa. Hãy liên hệ quản trị viên.");
        if (policy.RequireConfirmedEmail && user.EmailConfirmationRequired && !user.EmailConfirmed)
            throw new AiServiceException("email_unconfirmed", "Xác nhận email để dùng AI.");
    }

    public static AiServiceException DescribeProviderError(AiServiceException error, bool systemKey)
    {
        if (error.Code is "authentication" or "unauthorized" or "invalid_key" or "forbidden")
            return new(error.Code, "AI chưa sẵn sàng. Hãy liên hệ quản trị viên.");
        if (systemKey && error.Code is "quota" or "quota_daily" or "quota_exhausted" or "unavailable")
            return new(error.Code, "Dịch vụ AI đang quá tải hoặc hết quota. Vui lòng thử lại sau hoặc liên hệ quản trị viên.");
        return error;
    }

    private static AiServiceException Disabled() => new("system_disabled",
        "AI chưa sẵn sàng. Hãy liên hệ quản trị viên.");

    private sealed class Lease(Action release) : IDisposable
    {
        private int disposed;
        public void Dispose() { if (Interlocked.Exchange(ref disposed, 1) == 0) release(); }
    }
}
