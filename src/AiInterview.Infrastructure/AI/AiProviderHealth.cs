using System.Collections.Concurrent;

namespace AiInterview.Infrastructure.AI;

public sealed class AiProviderHealth
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> pausedUntil = new(StringComparer.Ordinal);

    public DateTimeOffset? PausedUntil(string provider, DateTimeOffset now) =>
        pausedUntil.TryGetValue(provider, out var until) && until > now ? until : null;

    public void Pause(string provider, DateTimeOffset until) =>
        pausedUntil.AddOrUpdate(provider, until, (_, current) => current > until ? current : until);
}
