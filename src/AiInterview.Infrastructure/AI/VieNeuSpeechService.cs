using System.Buffers.Binary;
using System.Net.Http.Json;
using System.Text;
using AiInterview.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AiInterview.Infrastructure.AI;

public sealed class VieNeuSpeechService(IHttpClientFactory clients, IOptions<VieNeuSpeechOptions> configuredOptions, TimeProvider time, ILogger<VieNeuSpeechService> logger)
{
    private readonly VieNeuSpeechOptions options = configuredOptions.Value;
    private long pausedUntilTicks;
    public TimeSpan Timeout => TimeSpan.FromSeconds(options.TimeoutSeconds);
    public bool IsAvailable => !string.IsNullOrWhiteSpace(options.BaseUrl) && time.GetUtcNow().UtcTicks >= Interlocked.Read(ref pausedUntilTicks);

    public async Task<HttpResponseMessage?> OpenAsync(string text, InterviewLanguage language, CancellationToken ct)
    {
        if (!IsAvailable) return null;
        var voice = (language == InterviewLanguage.English ? options.VoiceEnglish : options.VoiceVietnamese).Trim().Normalize(NormalizationForm.FormC);
        using var message = new HttpRequestMessage(HttpMethod.Post, options.BaseUrl.Trim().TrimEnd('/') + "/v1/audio/speech")
        {
            Content = JsonContent.Create(new { input = text, voice, response_format = "wav", sample_rate = 24000 })
        };
        using var start = CancellationTokenSource.CreateLinkedTokenSource(ct);
        start.CancelAfter(TimeSpan.FromSeconds(options.StartTimeoutSeconds));
        HttpResponseMessage? response = null;
        try
        {
            response = await clients.CreateClient(nameof(VieNeuSpeechService)).SendAsync(message, HttpCompletionOption.ResponseHeadersRead, start.Token);
            if (response.IsSuccessStatusCode) return response;
            logger.LogWarning("VieNeu TTS trả mã {StatusCode}, dùng nguồn giọng đọc khác.", (int)response.StatusCode);
        }
        catch (HttpRequestException error)
        {
            Interlocked.Exchange(ref pausedUntilTicks, time.GetUtcNow().AddSeconds(options.CooldownSeconds).UtcTicks);
            logger.LogWarning("Không kết nối được VieNeu TTS ({Error}), tạm nghỉ {Seconds} giây.", error.HttpRequestError, options.CooldownSeconds);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("VieNeu TTS chưa phản hồi sau {Seconds} giây, dùng nguồn giọng đọc khác.", options.StartTimeoutSeconds);
        }
        response?.Dispose();
        return null;
    }

    public static bool TryFixWavHeader(byte[] audio)
    {
        if (audio.Length < 12 || !audio.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !audio.AsSpan(8, 4).SequenceEqual("WAVE"u8)) return false;
        for (long at = 12; at + 8 <= audio.Length;)
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(audio.AsSpan((int)at + 4, 4));
            if (audio.AsSpan((int)at, 4).SequenceEqual("data"u8))
            {
                BinaryPrimitives.WriteUInt32LittleEndian(audio.AsSpan(4, 4), (uint)(audio.Length - 8));
                BinaryPrimitives.WriteUInt32LittleEndian(audio.AsSpan((int)at + 4, 4), (uint)(audio.Length - at - 8));
                return true;
            }
            at += 8L + size + (size & 1);
        }
        return false;
    }
}
