using AiInterview.Application.Interfaces;
using AiInterview.Infrastructure.AI;
using AiInterview.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AiInterview.Web.Services;

public sealed class CurrentUserAiConfiguration(IOptions<AiProviderOptions> provider, IOptions<GeminiOptions> gemini, IOptions<OpenAiOptions> openAi,
    IOptions<OpenAiCompatibleOptions>? compatible = null, AiProviderHealth? health = null, TimeProvider? time = null, ILogger<FallbackAiService>? logger = null)
{
    public IAiService CreateService(IHttpClientFactory clients, DbContextOptions<AppDbContext> dbOptions, AiRequestLimiter limiter)
    {
        IAiService Create(string name, bool chained) => name switch
        {
            "Gemini" => new GeminiAiService(clients.CreateClient(nameof(GeminiAiService)), dbOptions, chained ? Options.Create(NoRetry(gemini.Value)) : gemini, limiter, true),
            "OpenAI" => new OpenAiService(clients.CreateClient(nameof(OpenAiService)), dbOptions, chained ? Options.Create(NoRetry(openAi.Value)) : openAi, limiter, true),
            _ => new OpenAiCompatibleService(clients.CreateClient(nameof(OpenAiCompatibleService)), dbOptions,
                (compatible?.Value.Endpoints ?? []).Single(x => x.Name == name), limiter, true)
        };
        IReadOnlyList<string> names = provider.Value.Providers.Count > 0 ? provider.Value.Providers : [provider.Value.Provider == "OpenAI" ? "OpenAI" : "Gemini"];
        var configured = names.Where(x => Create(x, false).IsConfigured).ToList();
        if (configured is [] or ["Gemini" or "OpenAI"]) return Create(configured.FirstOrDefault() ?? names[0], false);
        return new FallbackAiService(configured.Select(x => Create(x, true)), health ?? new AiProviderHealth(), time ?? TimeProvider.System,
            TimeSpan.FromSeconds(provider.Value.FirstTextTimeoutSeconds), logger ?? NullLogger<FallbackAiService>.Instance);
    }

    private static GeminiOptions NoRetry(GeminiOptions x) => new()
    {
        ApiKey = x.ApiKey, Model = x.Model, MaxRequestsPerMinute = x.MaxRequestsPerMinute, TimeoutSeconds = x.TimeoutSeconds, MaxRetries = 0,
        MaxOutputTokens = x.MaxOutputTokens, QuestionThinkingLevel = x.QuestionThinkingLevel, IsFreeTier = x.IsFreeTier,
        InputPricePerMillionTokensUsd = x.InputPricePerMillionTokensUsd, OutputPricePerMillionTokensUsd = x.OutputPricePerMillionTokensUsd
    };

    private static OpenAiOptions NoRetry(OpenAiOptions x) => new()
    {
        ApiKey = x.ApiKey, Model = x.Model, MaxRequestsPerMinute = x.MaxRequestsPerMinute, TimeoutSeconds = x.TimeoutSeconds, MaxRetries = 0,
        MaxOutputTokens = x.MaxOutputTokens, InputPricePerMillionTokensUsd = x.InputPricePerMillionTokensUsd, OutputPricePerMillionTokensUsd = x.OutputPricePerMillionTokensUsd
    };
}
