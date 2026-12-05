using AiInterview.Application.Interfaces;
using AiInterview.Infrastructure.AI;
using AiInterview.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AiInterview.Web.Services;

public enum AiAccess { Ready, Unavailable, EmailUnconfirmed, ConsentRequired }
public sealed record AiAccessState(AiAccess Access, string Provider, string? Email = null, string? PreviousProvider = null);

public sealed class AiConsentService(AppDbContext db, IAiService ai, IOptionsMonitor<AiQuotaOptions>? quota = null)
{
    public async Task<AiAccessState> StateAsync(string userId, CancellationToken ct)
    {
        var policy = quota?.CurrentValue ?? new AiQuotaOptions();
        var user = await db.Users.AsNoTracking().Where(x => x.Id == userId)
            .Select(x => new { x.Email, x.EmailConfirmed, x.EmailConfirmationRequired, x.AiConsentProvider }).SingleOrDefaultAsync(ct);
        var access = !ai.IsConfigured || !policy.SystemKeyEnabled ? AiAccess.Unavailable
            : policy.RequireConfirmedEmail && user is { EmailConfirmationRequired: true, EmailConfirmed: false } ? AiAccess.EmailUnconfirmed
            : user?.AiConsentProvider != ai.Provider ? AiAccess.ConsentRequired
            : AiAccess.Ready;
        return new(access, ai.Provider, user?.Email, user?.AiConsentProvider == ai.Provider ? null : user?.AiConsentProvider);
    }

    public Task<bool> HasAsync(string userId, CancellationToken ct) =>
        db.Users.AnyAsync(x => x.Id == userId && x.AiConsentProvider == ai.Provider, ct);

    public async Task RequireAsync(string userId, CancellationToken ct)
    {
        if (!ai.IsConfigured) throw new AiServiceException("not_configured", "AI chưa sẵn sàng. Hãy liên hệ quản trị viên.");
        if (!await HasAsync(userId, ct)) throw Required();
    }

    public AiServiceException Required() => new("consent_required", $"Cần bạn đồng ý gửi dữ liệu cho {ai.Provider} trước khi tiếp tục.");

    public async Task<bool> GrantAsync(string userId, string? provider, CancellationToken ct) => provider == ai.Provider
        && await db.Users.Where(x => x.Id == userId).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.AiConsentProvider, ai.Provider).SetProperty(x => x.AiConsentAt, DateTimeOffset.UtcNow), ct) == 1;
}
