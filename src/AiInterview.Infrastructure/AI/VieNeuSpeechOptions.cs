namespace AiInterview.Infrastructure.AI;

public sealed class VieNeuSpeechOptions
{
    public string BaseUrl { get; set; } = "";
    public string VoiceVietnamese { get; set; } = "Hải Đăng";
    public string VoiceEnglish { get; set; } = "Hải Đăng";
    public int StartTimeoutSeconds { get; set; } = 5;
    public int TimeoutSeconds { get; set; } = 90;
    public int CooldownSeconds { get; set; } = 30;

    public bool IsValid() => (string.IsNullOrWhiteSpace(BaseUrl) || Uri.TryCreate(BaseUrl.Trim(), UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps) && url.UserInfo.Length == 0 && url.Query.Length == 0 && url.Fragment.Length == 0)
        && IsVoice(VoiceVietnamese) && IsVoice(VoiceEnglish)
        && StartTimeoutSeconds is >= 1 and <= 60 && TimeoutSeconds is >= 10 and <= 300 && StartTimeoutSeconds <= TimeoutSeconds
        && CooldownSeconds is >= 0 and <= 3600;

    private static bool IsVoice(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 64;
}
