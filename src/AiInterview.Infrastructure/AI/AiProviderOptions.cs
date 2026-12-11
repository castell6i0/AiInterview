namespace AiInterview.Infrastructure.AI;

public sealed class AiProviderOptions
{
    public string Provider { get; set; } = "Gemini";
    public List<string> Providers { get; set; } = [];
    public int FirstTextTimeoutSeconds { get; set; } = 12;

    public bool IsValid(OpenAiCompatibleOptions compatible) => Provider is "Gemini" or "OpenAI"
        && FirstTextTimeoutSeconds is >= 1 and <= 300
        && Providers.Distinct(StringComparer.OrdinalIgnoreCase).Count() == Providers.Count
        && Providers.All(x => x is "Gemini" or "OpenAI" || compatible.Endpoints.Any(e => e.Name == x))
        && string.Join(", ", Providers).Length <= 100;
}
