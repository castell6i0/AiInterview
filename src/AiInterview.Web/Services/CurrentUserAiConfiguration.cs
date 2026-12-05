using AiInterview.Application.Interfaces;
using AiInterview.Infrastructure.AI;
using AiInterview.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AiInterview.Web.Services;

public sealed class CurrentUserAiConfiguration(IOptions<AiProviderOptions> provider, IOptions<GeminiOptions> gemini, IOptions<OpenAiOptions> openAi)
{
    public IAiService CreateService(IHttpClientFactory clients, DbContextOptions<AppDbContext> dbOptions,
        AiRequestLimiter limiter) => provider.Value.Provider == "OpenAI"
            ? new OpenAiService(clients.CreateClient(nameof(OpenAiService)), dbOptions, openAi, limiter, true)
            : new GeminiAiService(clients.CreateClient(nameof(GeminiAiService)), dbOptions, gemini, limiter, true);
}
