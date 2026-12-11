using System.Text.RegularExpressions;

namespace AiInterview.Infrastructure.AI;

public sealed class OpenAiCompatibleOptions
{
    public List<OpenAiCompatibleEndpoint> Endpoints { get; set; } = [];
    public bool IsValid() => Endpoints.All(x => x.IsValid)
        && Endpoints.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Endpoints.Count;
}

public sealed class OpenAiCompatibleEndpoint
{
    public string Name { get; set; } = "";
    public string BaseUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 90;
    public int MaxRequestsPerMinute { get; set; } = 20;
    public TimeSpan MaximumCallDuration => TimeSpan.FromSeconds(2 * (Math.Clamp(TimeoutSeconds, 10, 300) + 70) + 60);

    public bool IsValid => Regex.IsMatch(Name ?? "", @"\A[A-Za-z0-9-]{1,20}\z")
        && !string.Equals(Name, "Gemini", StringComparison.OrdinalIgnoreCase) && !string.Equals(Name, "OpenAI", StringComparison.OrdinalIgnoreCase)
        && Uri.TryCreate(BaseUrl, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps
        && url.UserInfo.Length == 0 && url.Query.Length == 0 && url.Fragment.Length == 0
        && Regex.IsMatch(Model ?? "", @"\A[A-Za-z0-9][A-Za-z0-9._/:-]{0,98}\z")
        && !(ApiKey ?? "").Any(char.IsControl)
        && TimeoutSeconds is >= 10 and <= 300 && MaxRequestsPerMinute is >= 1 and <= 1000;
}
