using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AiInterview.Application.Interfaces;

namespace AiInterview.Infrastructure.AI;

internal sealed class OpenAiCompatibleUsage
{
    public int? Input { get; private set; }
    public int? Output { get; private set; }
    public int? Thinking { get; private set; }
    public void Read(JsonElement root)
    {
        if (!root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object) return;
        Input = Count(usage, "prompt_tokens") ?? Input;
        Output = Count(usage, "completion_tokens") ?? Output;
        if (usage.TryGetProperty("completion_tokens_details", out var details) && details.ValueKind == JsonValueKind.Object)
            Thinking = Count(details, "reasoning_tokens") ?? Thinking;
    }
    private static int? Count(JsonElement source, string key) => source.TryGetProperty(key, out var value)
        && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var count) && count >= 0 ? count : null;
}

internal static class OpenAiCompatibleProtocol
{
    public static string ReadResponse(string payload, OpenAiCompatibleUsage usage, string provider)
    {
        using var document = JsonDocument.Parse(payload);
        var text = Read(document.RootElement, usage, provider, "message", out var finished);
        if (!finished || text.Length == 0 || text.Length > GeminiProtocol.MaxResponseCharacters) throw GeminiProtocol.Malformed();
        return text;
    }

    internal static async Task<string> ReadStreamAsync(Stream stream, OpenAiCompatibleUsage usage, Func<string, Task> callback, string provider, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var text = new StringBuilder();
        var data = new StringBuilder();
        var finished = false;
        async Task FlushAsync()
        {
            if (data.Length == 0) return;
            var payload = data.ToString();
            data.Clear();
            if (payload.Trim() == "[DONE]") return;
            using var document = JsonDocument.Parse(payload);
            var chunk = Read(document.RootElement, usage, provider, "delta", out var done);
            finished |= done;
            if (text.Length + chunk.Length > GeminiProtocol.MaxResponseCharacters) throw GeminiProtocol.Malformed();
            text.Append(chunk);
            if (chunk.Length > 0) await callback(chunk);
        }
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (line.Length == 0) { await FlushAsync(); continue; }
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var value = line[5..].TrimStart(' ');
            if (data.Length + value.Length > GeminiProtocol.MaxResponseCharacters) throw GeminiProtocol.Malformed();
            if (data.Length > 0) data.Append('\n');
            data.Append(value);
        }
        await FlushAsync();
        if (!finished || text.Length == 0) throw GeminiProtocol.Malformed();
        return text.ToString();
    }

    private static string Read(JsonElement root, OpenAiCompatibleUsage usage, string provider, string part, out bool finished)
    {
        finished = false;
        if (root.ValueKind != JsonValueKind.Object) throw GeminiProtocol.Malformed();
        usage.Read(root);
        if (root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null) throw Error(null, root.GetRawText(), provider);
        if (!root.TryGetProperty("choices", out var choices)) return "";
        if (choices.ValueKind != JsonValueKind.Array) throw GeminiProtocol.Malformed();
        if (choices.GetArrayLength() == 0) return "";
        var choice = choices[0];
        if (choice.ValueKind != JsonValueKind.Object) throw GeminiProtocol.Malformed();
        var text = "";
        if (choice.TryGetProperty(part, out var message) && message.ValueKind == JsonValueKind.Object)
        {
            if (message.TryGetProperty("refusal", out var refusal) && refusal.ValueKind == JsonValueKind.String && refusal.GetString() is { Length: > 0 })
                throw Blocked(provider);
            if (message.TryGetProperty("content", out var content) && content.ValueKind != JsonValueKind.Null)
                text = content.ValueKind == JsonValueKind.String ? content.GetString()! : throw GeminiProtocol.Malformed();
        }
        if (choice.TryGetProperty("finish_reason", out var finish) && finish.ValueKind != JsonValueKind.Null)
        {
            var reason = finish.ValueKind == JsonValueKind.String ? finish.GetString() : null;
            if (reason == "length") throw new AiServiceException("truncated", "Phản hồi AI vượt giới hạn độ dài. Dữ liệu được giữ để bạn có thể thử lại.");
            if (reason == "content_filter") throw Blocked(provider);
            if (reason != "stop") throw GeminiProtocol.Malformed();
            finished = true;
        }
        return text;
    }

    public static AiServiceException Error(HttpStatusCode? statusCode, string payload, string provider)
    {
        string? code = null, type = null, message = null;
        try
        {
            using var document = JsonDocument.Parse(payload);
            var error = document.RootElement;
            if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("error", out var nested) && nested.ValueKind == JsonValueKind.Object) error = nested;
            if (error.ValueKind == JsonValueKind.Object)
            {
                code = StringProperty(error, "code");
                type = StringProperty(error, "type");
                message = StringProperty(error, "message");
                if (statusCode is null && error.TryGetProperty("code", out var number) && number.ValueKind == JsonValueKind.Number
                    && number.TryGetInt32(out var status) && status is >= 400 and <= 599) statusCode = (HttpStatusCode)status;
            }
        }
        catch (JsonException) { }
        var daily = Regex.IsMatch($"{code} {type} {message}", @"per[\s_-]?day", RegexOptions.IgnoreCase);
        if (code == "json_validate_failed" || message?.StartsWith("Generated JSON does not match the expected schema", StringComparison.OrdinalIgnoreCase) == true)
            return new("invalid_response", $"{provider} trả về nội dung chưa đúng cấu trúc. Dữ liệu của bạn vẫn được giữ; vui lòng thử lại.");
        if (statusCode == HttpStatusCode.PaymentRequired || code is "insufficient_quota" or "billing_hard_limit_reached" or "credit_balance_exhausted"
            or "organization_spend_limit_exceeded" or "project_spend_limit_exceeded" or "organization_usage_limit_exceeded"
            or "usage_limit_exceeded" || type == "insufficient_quota")
            return new("quota_exhausted", $"Kết nối {provider} đã hết hạn mức hoặc hết tín dụng. Dữ liệu vẫn được giữ. Hãy thử lại sau hoặc liên hệ quản trị viên.");
        if (code is "invalid_api_key" or "permission_denied" or "insufficient_permissions" || type is "authentication_error" or "permission_error"
            || statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            return new("authentication", $"Kết nối {provider} chưa dùng được. Hãy liên hệ quản trị viên.");
        if (code == "model_not_found" || statusCode == HttpStatusCode.NotFound)
            return new("model_unavailable", $"Model {provider} đang cấu hình chưa dùng được. Hãy liên hệ quản trị viên.");
        if (code is "context_length_exceeded" or "request_too_large" || statusCode == HttpStatusCode.RequestEntityTooLarge)
            return new("request_too_large", $"Nội dung buổi luyện vượt giới hạn của kết nối {provider} hiện tại. Dữ liệu vẫn được giữ. Hãy liên hệ quản trị viên để được hỗ trợ.");
        if (statusCode == HttpStatusCode.TooManyRequests || code is "rate_limit_exceeded" or "slow_down" || type == "rate_limit_error")
            return daily
                ? new("quota_daily", $"Kết nối {provider} đã hết hạn mức trong ngày. Buổi luyện và điểm đã chấm được giữ. Hãy thử lại sau hoặc liên hệ quản trị viên.")
                : new("quota", $"{provider} đang giới hạn lượt gọi. Chờ một chút rồi thử lại.");
        if (code is "timeout" or "request_timeout" || type == "timeout_error" || statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout)
            return new("timeout", $"{provider} phản hồi quá lâu. Dữ liệu đã được giữ để thử lại.");
        if (code is "server_error" or "server_is_overloaded" || type is "server_error" or "service_unavailable_error"
            || statusCode >= HttpStatusCode.InternalServerError || statusCode is null && type != "invalid_request_error")
            return new("unavailable", $"{provider} tạm thời không khả dụng. Vui lòng thử lại sau.");
        return new("invalid_request", $"{provider} chưa chấp nhận yêu cầu. Hãy liên hệ quản trị viên.");
    }
    private static string? StringProperty(JsonElement source, string name) => source.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static AiServiceException Blocked(string provider) => new("blocked", $"{provider} chưa thể xử lý nội dung này theo bộ lọc của nhà cung cấp. Hãy kiểm tra nội dung rồi thử lại.");
}
