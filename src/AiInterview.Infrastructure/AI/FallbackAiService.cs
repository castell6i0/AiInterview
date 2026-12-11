using AiInterview.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace AiInterview.Infrastructure.AI;

public sealed class FallbackAiService(IEnumerable<IAiService> providers, AiProviderHealth health, TimeProvider time,
    TimeSpan firstTextTimeout, ILogger<FallbackAiService> logger) : IAiService
{
    private const string RetryHint = "\nA prior attempt could not complete or validate. Return complete, valid JSON meeting every requirement.";
    private readonly IAiService[] members = providers.Where(x => x.IsConfigured).ToArray();
    private IAiService? lastSuccess;
    private int Budget => Math.Max(3, members.Length);
    public bool IsConfigured => members.Length > 0;
    public string Provider => string.Join(", ", members.Select(x => x.Provider));
    public string Model => (lastSuccess ?? members.FirstOrDefault()) is { } member ? $"{member.Provider}/{member.Model}" : "";
    public TimeSpan MaximumCallDuration => Budget * members.Select(x => x.MaximumCallDuration).DefaultIfEmpty().Max();

    public async Task<T> GenerateAsync<T>(AiRequest request, Func<T, string?> validate,
        Func<string, Task>? onText = null, CancellationToken cancellationToken = default)
    {
        if (members.Length == 0) throw new AiServiceException("not_configured", "AI chưa sẵn sàng. Hãy liên hệ quản trị viên.");
        var skipped = new HashSet<IAiService>();
        var cursor = 0;
        AiServiceException? last = null;
        for (var attempt = 1; attempt <= Budget; attempt++)
        {
            var member = Next(ref cursor, skipped);
            var forced = member is null && attempt == 1;
            if (forced) member = members.MinBy(x => health.PausedUntil(x.Provider, time.GetUtcNow()));
            if (member is null) break;
            if (attempt > 1 && onText is not null) await onText("");
            var call = attempt == 1 ? request : request with { SystemInstruction = request.SystemInstruction + RetryHint };
            using var firstText = onText is null ? null : new CancellationTokenSource(firstTextTimeout, time);
            using var linked = firstText is null ? null : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, firstText.Token);
            var textShown = false;
            Func<string, Task>? relay = onText is null || firstText is null ? null : text =>
            {
                firstText.CancelAfter(Timeout.InfiniteTimeSpan);
                if (text.Length == 0 && !textShown) return Task.CompletedTask;
                textShown = text.Length > 0;
                return onText(text);
            };
            try
            {
                var result = await member.GenerateAsync(call, validate, relay, linked?.Token ?? cancellationToken);
                lastSuccess = member;
                return result;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                last = new AiServiceException("timeout", $"{member.Provider} phản hồi quá lâu. Dữ liệu của bạn đã được giữ để thử lại.");
            }
            catch (AiServiceException error) when (Switches(error.Code))
            {
                last = error;
            }
            Rest(member, last.Code);
            if (forced) break;
            if (last.Code is not ("invalid_response" or "truncated")) skipped.Add(member);
        }
        throw last ?? GeminiProtocol.Malformed();
    }

    private IAiService? Next(ref int cursor, HashSet<IAiService> skipped)
    {
        var now = time.GetUtcNow();
        for (var step = 0; step < members.Length; step++)
        {
            var member = members[cursor++ % members.Length];
            if (!skipped.Contains(member) && health.PausedUntil(member.Provider, now) is null) return member;
        }
        return null;
    }

    private void Rest(IAiService member, string code)
    {
        var now = time.GetUtcNow();
        DateTimeOffset? until = code switch
        {
            "quota_daily" when member.Provider == "Gemini" => GeminiAiService.NextQuotaReset(now),
            "quota_daily" or "quota_exhausted" or "authentication" or "model_unavailable" or "configuration" or "invalid_request" => now.AddHours(1),
            "quota" or "unavailable" or "timeout" or "network" => now.AddSeconds(60),
            _ => null
        };
        if (until is { } value) health.Pause(member.Provider, value);
        if (code is "authentication" or "model_unavailable" or "configuration" or "invalid_request")
            logger.LogWarning("AI {Provider} lỗi {Code}, tạm nghỉ đến {Until}.", member.Provider, code, until);
    }

    private static bool Switches(string code) => code is "quota_daily" or "quota_exhausted" or "quota" or "unavailable" or "timeout" or "network"
        or "invalid_response" or "truncated" or "schema_rejected" or "request_too_large"
        or "authentication" or "model_unavailable" or "configuration" or "invalid_request";
}
