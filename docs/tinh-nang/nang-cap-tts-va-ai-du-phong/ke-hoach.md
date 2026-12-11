# Kế hoạch: giọng đọc mã nguồn mở và AI dự phòng

Tài liệu này dùng để **giao thẳng cho một AI agent** (Claude Code, Cursor, Codex...) hoặc cho người làm. Agent chỉ cần đọc file này và repo là làm được, không cần thêm ngữ cảnh khác.

Có hai phần độc lập, hai người làm song song được:

- **Phần A: giọng đọc câu hỏi (TTS).** Thay Gemini TTS bằng VieNeu-TTS, mã nguồn mở, đọc tốt cả tiếng Việt lẫn tiếng Anh.
- **Phần B: phỏng vấn dạng text.** Tạo câu hỏi nhanh hơn. Khi một AI hết lượt hoặc lỗi thì tự chuyển sang AI khác.

## Trạng thái

Đội: PM (phiên chính), `dev-senior`, `tester-senior`. Làm Phần B trước; Phần A nghe thử song song. Chủ dự án chọn chỉ test tự động, không gọi AI thật, nên B-1 chưa đo.

**Phần B**

- [x] B2.1 Gemini `QuestionThinkingLevel`
- [x] B2.2 `OpenAiCompatibleService`, protocol và test
- [x] B2.3 `AiProviderHealth`, `FallbackAiService` và test
- [x] B2.4 Nối `CurrentUserAiConfiguration`, `Program.cs`, migration
- [x] B2.5 `Configure.ps1` và tài liệu
- [x] Tester kiểm độc lập Phần B (11/12).
  - Lượt 1: ĐẠT, kèm 2 lỗi nặng: json_object bị đồng hồ chữ đầu cắt; `json_validate_failed` làm provider bị tạm nghỉ 1 giờ.
  - Lượt 2 kiểm lại: ĐẠT. 524/524 test .NET, 57/57 JS, 9/9 script. 16/16 đột biến đều bị test bắt. Bảng B0 87/87.
  - Sau lượt 2 chỉ sửa tài liệu: ngoại lệ của `FirstTextTimeoutSeconds` khi dùng JSON không stream, và cách thử lại khi chỉ có một provider. Không đổi code.

**Phần A**

- [x] A1 Cài VieNeu, tạo WAV mẫu (11/12: cài vào `%LOCALAPPDATA%\VieNeu-TTS`, 25 giọng, âm thanh đầu tiên 0,33–0,56 giây, RTF 0,53–0,85 trên Ryzen 5 6650U fp32)
- [x] A1 Chủ dự án nghe và chọn giọng: `Hải Đăng` cho cả tiếng Việt và tiếng Anh
- [x] A2–A6 Dev làm (11/12).
  - 536/536 test .NET, 62/62 JS, 9/9 script, quét secret pass. 32 đột biến đều bị test bắt.
  - Đã đối chiếu với VieNeu thật: nhận đủ byte theo đúng log server.
- [x] Tester kiểm độc lập Phần A (11/12).
  - Lượt 1: ĐẠT, kèm 1 lỗi nặng: `TryFixWavHeader` lặp vô hạn khi chunk có kích thước gần 4 GB.
  - Lượt 2 kiểm lại: ĐẠT. 541/541 test .NET, 63/63 JS, 9/9 script. Mọi đột biến đều bị test bắt.
- [x] PM đo thật A-1 đến A-5 (11/12).
  - Môi trường: web ở cổng 5207, DB `AiInterview_Test_UiA`, VieNeu fp32, Chromium của app. Không nạp user-secrets; provider là endpoint giả, không gọi AI thật.
  - A-1: âm thanh đầu tiên sau 0,49 giây (câu tiếng Việt 50 từ, 14,3 giây audio) và 0,48 giây (câu tiếng Anh). Prefetch nhận 204. Lần bấm sau lấy từ cache sau 16 ms, đủ 685.484 byte, không có POST mới lên VieNeu.
  - A-2: `AiRequestLogs` không có dòng nào, tức không phát sinh lượt Gemini TTS.
  - A-3: VieNeu ở cổng đóng thì lần đầu chuyển sang giọng trình duyệt sau 2,13 giây; lần sau, trong thời gian tạm nghỉ, sau 0,06 giây. Nhánh lùi về Gemini chưa đo thật, vì không gọi AI thật.
  - A-4: cả buổi tiếng Việt và tiếng Anh đều phát bằng VieNeu. Giọng Hải Đăng được kiểm bằng test request body; chủ dự án chưa nghe trực tiếp trong app.
  - A-5: bấm đọc lại khi đang phát thì `AudioContext` cũ đóng ngay (0 ms). VieNeu dừng lượt cũ ở 2,3 giây (mới tạo 4 giây audio); lượt mới phát sau 0,75 giây.

---

## 1. Bối cảnh

**Dự án:** InterviewLab, luyện phỏng vấn với AI.

- Nền tảng: ASP.NET Core MVC .NET 8, EF Core, SQL Server LocalDB.
- Code chia 4 project: `src/AiInterview.Domain`, `Application`, `Infrastructure`, `Web`.
- Test nằm ở `tests/AiInterview.Tests` (xUnit) và `tests/browser` (node:test).

**Vấn đề hiện tại:**

1. **Giọng đọc** (`GeminiAiService.SpeakAsync`, gọi từ `InterviewsController.Speech`):
   - Mỗi câu hỏi mới tốn một lượt Gemini TTS, nên hết hạn mức rất nhanh.
   - Khi `AI:Provider` là OpenAI thì endpoint trả 404 và người dùng chỉ nghe được giọng của trình duyệt.
2. **Phỏng vấn dạng text:**
   - Chỉ có **một** provider tại một thời điểm, chọn bằng `AI:Provider`, là `Gemini` hoặc `OpenAI`.
   - Gemini chậm hoặc hết lượt thì người dùng phải chờ hết các lần retry (`MaxRetries`, `TimeoutSeconds`), rồi mới nhận lỗi.
   - Request Gemini không đặt mức suy nghĩ (thinking), nên model mặc định suy nghĩ nhiều và tạo câu hỏi chậm.
   - STT (Moonshine, chạy trong trình duyệt) đang ổn. **Không đụng tới.**

**Mục tiêu:**

- Giọng đọc tự nhiên, tốt cả tiếng Anh lẫn tiếng Việt, không tốn lượt AI trả phí.
- Tạo câu hỏi nhanh. Hết lượt hoặc lỗi ở AI này thì tự chuyển sang AI khác ngay.
- **Người dùng cuối không phải cấu hình gì.** Mọi cấu hình nằm ở phía người chạy server.

---

## 2. Quy tắc bắt buộc cho người hoặc agent làm

1. **Chỉ sửa các file có trong danh sách "Được sửa" của phần mình.** Cần đụng file ngoài danh sách thì dừng lại, hỏi chủ dự án. Không tự mở rộng phạm vi, không "tiện tay" refactor hay format lại code không liên quan.
2. **Không bao giờ đưa API key, token hay mật khẩu vào file trong repo, vào log hay vào commit.**
   - Máy dev: key lưu bằng `dotnet user-secrets` qua `Configure.ps1`. User-secrets **chỉ được nạp ở môi trường Development** (`Program.cs:18`).
   - Máy chủ (Production): dùng biến môi trường, ví dụ `Gemini__ApiKey`, hoặc `appsettings.Local.json` (đã nằm trong `.gitignore`).
   - `appsettings*.json` trong repo chỉ chứa chuỗi rỗng.
   - Trước khi commit, chạy `./Test-SourceSecrets.ps1`.
3. **Không thêm package NuGet hay npm mới.**
   - VieNeu là một dịch vụ chạy riêng, gọi qua HTTP. Nó không phải một dependency của repo.
   - Muốn thêm thư viện thì hỏi chủ dự án trước.
4. **Không viết comment trong code.** Đây là quy ước của dự án. Ngoại lệ duy nhất: một dòng giải thích "vì sao" mà code không tự nói được.
5. **Giữ phong cách code hiện có.** File C# viết dày, dùng primary constructor, record, thông báo lỗi tiếng Việt có dấu. Theo đúng mẫu của `GeminiAiService` và `OpenAiService`.
6. **Không làm mất dữ liệu.**
   - Lỗi AI phải giữ nguyên câu trả lời và bản nháp của người dùng, như hiện tại.
   - Không xoá tính năng đang có khi chưa hỏi chủ dự án.
7. **Cơ sở dữ liệu:** chỉ chạy SQL trên DB có tên bắt đầu bằng `AiInterview_Test_`. Không đụng DB nào khác, nhất là `AiInterview` (DB của môi trường Development, trên `(localdb)\MSSQLLocalDB`) và `AiInterview_UiPreview`. Không chạy `dotnet ef database update` vào các DB này.
8. **Gọi AI thật:** chỉ bằng key của chính bạn, và chỉ ở bước "Kiểm chứng thật". Test tự động luôn dùng fake `HttpMessageHandler`, không gọi mạng.
9. **Dòng kết thúc:**
   - Line ending: repo bật `core.autocrlf=true`. Giữ đúng kiểu xuống dòng sẵn có của từng file (xem bằng `git ls-files --eol <file>`), không để một file trộn LF với CRLF.
   - Kiểm tra bằng `git diff --stat`: diff phải đúng số dòng đã sửa.
   - Test SQL chạy trên LocalDB instance riêng `(localdb)\AiInterviewDev`. Mỗi test tự tạo DB `AiInterview_Test_<guid>` rồi tự xoá. Chưa có instance thì tạo theo `docs/DATABASE-SECURITY.vi.md` (`SqlLocalDB.exe create AiInterviewDev`, rồi `start`).
10. **Mỗi phần một nhánh riêng, mở PR riêng.** Không push thẳng lên `main`.

**Lệnh kiểm chứng chung**, chạy ở thư mục gốc repo:

```powershell
dotnet build AiInterview.sln -c Release --nologo -v q
$env:AIINTERVIEW_TEST_SQL="1"; dotnet test tests/AiInterview.Tests -c Release --no-build
node --test tests/browser/*.test.cjs
./Test-SourceSecrets.ps1
```

Trước khi bắt đầu, chạy bộ lệnh này một lần để ghi lại số test đang pass, làm mốc so sánh. Kết thúc phải có **0 warning, 0 error**, và không test cũ nào chuyển sang fail.

---

## 3. Hai phần đụng chung file nào

Hai phần chỉ dùng chung ba file: `src/AiInterview.Web/Program.cs`, `src/AiInterview.Web/appsettings.json` và `docs/AI-CONFIGURATION.vi.md`. Quy tắc:

- Mỗi phần chỉ **thêm** khối của mình:
  - Phần A: các dòng đăng ký `Speech:VieNeu`, section `"Speech"`, mục tài liệu có sẵn "Chọn giọng đọc tiếng Việt hoặc tiếng Anh".
  - Phần B: các dòng AI provider, section `"AI"`, `"OpenAiCompatible"`, mục tài liệu mới "Chuỗi AI dự phòng" và mục có sẵn "Chuyển Gemini hoặc OpenAI".
- Không sửa khối của phần kia.
- PR nào merge sau thì rebase lại và xử lý conflict. Conflict chỉ có thể là hai khối thêm vào nằm cạnh nhau.

Phần A **không được** dựa vào việc `IAiService` là `GeminiAiService`, vì sau Phần B thì `IAiService` sẽ là một chuỗi provider. Xem bước A4.

---

## Phần A: giọng đọc bằng VieNeu-TTS

### A0. Model đã chọn và lý do

[VieNeu-TTS v3 Turbo](https://github.com/pnnbao97/VieNeu-TTS):

- License Apache-2.0 cho cả code và weights. Audio từ các giọng có sẵn được phép dùng thương mại.
- Đọc chen Anh–Việt trong cùng một câu, huấn luyện trên khoảng 10.000 giờ âm thanh Anh–Việt.
- Có sẵn server tương thích OpenAI, `POST /v1/audio/speech`, và server **stream** WAV theo từng đoạn.
  - Âm thanh đầu tiên ra sau khoảng 0,3–0,6 giây trên CPU.
  - RTF khoảng 0,6 ở chế độ fp32, tức là đọc nhanh hơn thời gian thực.
- Có khoảng 23–25 giọng có sẵn, gồm cả nam và nữ. README và model card ghi số khác nhau, nên lấy danh sách thật từ `GET /v1/voices`.

Đã cân nhắc và loại:

- Kokoro: bản gốc không có tiếng Việt, còn bản tiếng Việt lại không đọc được tiếng Anh.
- Các bản VieNeu chạy trong trình duyệt: còn thử nghiệm, phải tải 190–270 MB về máy người dùng.
- Piper, MMS: giọng nghe như robot.
- F5-TTS và viXTTS bản tiếng Việt: license không cho dùng thương mại.

Thông tin về server VieNeu, theo mã nguồn `apps/openai_speech.py` của repo VieNeu, cần kiểm lại khi làm:

- **Request:**
  - `{ "input": "...", "voice": "<tên giọng có dấu>", "response_format": "wav"|"pcm", "sample_rate": 48000|24000|16000|8000 }`
  - Các trường `speed` và `instructions` bị bỏ qua.
  - `stream_format`: `"audio"` (mặc định, body dạng chunked) hoặc `"sse"`.
- **Response:**
  - WAV dạng stream, phần header có kích thước RIFF/data là `0xFFFFFFFF`.
  - Header trả kèm `X-Sample-Rate`.
- **Hàng đợi:**
  - CPU fp32 chỉ xử lý 1 luồng; int8 xử lý 2.
  - Hàng đợi đầy thì trả 429 kèm `Retry-After`.
- **Cách chạy:**
  - `uv sync`, rồi `uv run python -m apps.openai_speech`. Server mặc định ở `127.0.0.1:8000`.
  - Biến môi trường `VIENEU_BACKEND=onnx`, `VIENEU_PRECISION=fp32|int8`.
- **Cảnh báo:** int8 chỉ dùng được trên CPU có VNNI (Intel Alder Lake trở lên, AMD Zen 4 trở lên). CPU không có VNNI mà chạy int8 thì đọc ra tiếng lảm nhảm, nên **mặc định dùng fp32**.
- **Danh sách giọng:** gọi `GET /v1/voices`.

### A1. Cổng duyệt: nghe thử trước khi viết code

1. Cài VieNeu ở **ngoài repo**, mặc định `%LOCALAPPDATA%\VieNeu-TTS` (cùng chỗ với script ở A2). Cần có sẵn `git` và [`uv`](https://docs.astral.sh/uv/):
   - `git clone https://github.com/pnnbao97/VieNeu-TTS`
   - `uv sync`
   - `$env:VIENEU_PRECISION="fp32"; uv run python -m apps.openai_speech`
   - Lần chạy đầu tải model từ Hugging Face, cỡ vài trăm MB.
2. Gọi `GET /v1/voices` để lấy danh sách giọng.
3. Tạo file WAV cho 4 câu, mỗi câu đọc bằng 3 giọng (cả nam và nữ):
   - Hai câu hỏi tiếng Việt có thuật ngữ, ví dụ: "Bạn hãy giải thích sự khác nhau giữa REST API và GraphQL, khi nào nên dùng C# async/await?"
   - Hai câu tiếng Anh thuần, ví dụ: "Suppose you are given a dataset containing customer purchase logs with columns for 'UserID', 'TransactionAmount', and 'PurchaseTimestamp'. Could you design a brief plan for an exploratory data analysis process?"
4. Đo thời gian ra byte đầu tiên và tổng thời gian tạo cho từng file.
5. **Gửi các file WAV cùng số đo cho chủ dự án và chờ chốt:**
   - Tiếng Anh thuần có đạt không.
   - Giọng nào dùng cho tiếng Việt, giọng nào cho tiếng Anh.

   Nếu tiếng Anh thuần không đạt, **dừng Phần A** và báo lại. Phương án thay thế là chỉ dùng VieNeu cho buổi tiếng Việt.

### A2. Danh sách file

**Được sửa hoặc tạo:**

| File | Việc |
|---|---|
| `src/AiInterview.Infrastructure/AI/VieNeuSpeechOptions.cs` (mới) | `BaseUrl`, `VoiceVietnamese`, `VoiceEnglish`, `StartTimeoutSeconds` (mặc định 5, thời gian tối đa chờ VieNeu trả header), `TimeoutSeconds` (mặc định 90, tổng thời gian một lần đọc), `CooldownSeconds` (mặc định 30) |
| `src/AiInterview.Infrastructure/AI/VieNeuSpeechService.cs` (mới) | Gọi VieNeu, trả về stream |
| `src/AiInterview.Web/Program.cs` | Chỉ thêm: `Configure<VieNeuSpeechOptions>` cùng `ValidateOnStart`, `AddHttpClient` riêng, đăng ký `VieNeuSpeechService` và nguồn Gemini TTS (xem A4) |
| `src/AiInterview.Web/appsettings.json` | Thêm section `"Speech": { "VieNeu": { "BaseUrl": "", "VoiceVietnamese": "...", "VoiceEnglish": "..." } }`, giọng lấy từ kết quả A1 |
| `src/AiInterview.Web/appsettings.Development.json` | `Speech:VieNeu:BaseUrl = "http://127.0.0.1:8000"`, để máy dev có VieNeu thì tự dùng, không có thì tự lùi về nguồn khác |
| `src/AiInterview.Web/Controllers/InterviewsController.cs` | **Chỉ** action `Speech`. **Không đổi constructor**: 5 file test đang khởi tạo controller này trực tiếp. Lấy service mới bằng `HttpContext.RequestServices`, đúng cách action này đang lấy `IMemoryCache` |
| `src/AiInterview.Web/wwwroot/js/speech.js` | **Chỉ** `BrowserTextToSpeech.playAudio`, `prefetch`, `stop` (để ngắt phần phát stream) và câu thông báo trong `speak` |
| `src/AiInterview.Web/Views/Interviews/Room.cshtml` | **Chỉ** chuyển `selected` của ô "Tốc độ đọc" sang option `1` |
| `scripts/Start-VieNeu.ps1` (mới) | Cài vào `%LOCALAPPDATA%\VieNeu-TTS` nếu chưa có (clone, `uv sync`), cho đổi chỗ bằng `-Path`, rồi chạy server ở 127.0.0.1:8000 với `VIENEU_BACKEND=onnx`, `VIENEU_PRECISION=fp32`, `uv run python -m apps.openai_speech` (đúng các lệnh PM đã dùng ở A1). Báo lỗi rõ ràng khi thiếu `git` hoặc `uv` |
| `tests/AiInterview.Tests/VieNeuSpeechTests.cs` (mới) | Test .NET, xem A6. Dựng `ControllerContext` có `RequestServices` chứa cache và các service giọng đọc |
| `tests/browser/speech-tts.test.cjs` | Test nhánh phát stream và nhánh lùi về nguồn khác. Test cũ "Gemini audio plays first..." phải vẫn pass hoặc chỉ sửa đúng phần liên quan tới `playAudio` |
| `docs/AI-CONFIGURATION.vi.md` | Viết lại mục "Chọn giọng đọc tiếng Việt hoặc tiếng Anh": cách chạy VieNeu, chọn giọng, cảnh báo fp32/int8, thứ tự VieNeu → Gemini → trình duyệt. Bỏ các câu đã sai: "giọng đọc do trình duyệt và thiết bị cung cấp", "không tự đổi thành OpenAI TTS", "13 kiểm thử TTS" |

**Không được đụng:** STT Moonshine (`MoonshineSpeechToText`, `wwwroot/lib/moonshine`), `interview-room.js`, `GeminiAiService.cs`, tức là giữ nguyên `SpeakAsync`, và mọi file của Phần B.

### A3. `VieNeuSpeechService`

- Có một hàm `Task<HttpResponseMessage?> OpenAsync(string text, InterviewLanguage language, CancellationToken ct)`.
  - `BaseUrl` rỗng thì trả `null`.
  - Gửi `POST {BaseUrl}/v1/audio/speech` với body `{ input, voice, response_format: "wav", sample_rate: 24000 }`. Dùng 24 kHz để nhẹ hơn một nửa so với 48 kHz mà tai người vẫn nghe như nhau.
  - Chọn giọng theo `language`.
  - Đọc response bằng `HttpCompletionOption.ResponseHeadersRead`.
  - Status khác 2xx, lỗi kết nối hoặc quá `StartTimeoutSeconds` mà chưa có header: dispose response rồi trả `null`, ghi log mức Warning.
  - **Tạm nghỉ sau lỗi kết nối:** không kết nối được thì không gọi VieNeu nữa trong `CooldownSeconds`, để trả về `null` ngay. Lý do: trên Windows, kết nối tới một cổng không có server có thể mất khoảng 2 giây; không có cơ chế này thì lần bấm nào cũng chậm thêm 2 giây khi VieNeu đang tắt. Lỗi 429 (đang bận) thì không tạm nghỉ.
  - `ct` phải nối với `HttpContext.RequestAborted`. Người dùng bấm dừng hoặc chuyển câu thì request lên VieNeu bị hủy ngay, nhả luồng duy nhất của CPU. Không làm vậy thì lần bấm sau sẽ gặp 429 và tốn một lượt Gemini.
  - **Không log nội dung câu hỏi.**
  - Nhận `TimeProvider` qua constructor để test được thời gian tạm nghỉ. `Program.cs` đã đăng ký `TimeProvider.System`.
- **Không** đi qua `AiRequestLimiter`, không tính hạn mức AI, vì đây là dịch vụ local và không gửi dữ liệu ra ngoài.
- Options được kiểm tra khi app khởi động:
  - `BaseUrl` rỗng, hoặc là URL tuyệt đối `http`/`https`.
  - Tên giọng không rỗng, dài tối đa 64 ký tự.

### A4. Endpoint `InterviewsController.Speech`

Thứ tự xử lý mới, giữ nguyên các kiểm tra hiện có (quyền sở hữu turn, consent):

0. **Điều kiện đầu hàm:** hiện là `question is null || ai is not GeminiAiService gemini || !ai.IsConfigured` thì trả 404. Bỏ vế `ai is not GeminiAiService`, giữ hai vế còn lại. Kiểm tra consent (403) giữ nguyên và chạy **trước mọi nguồn**, kể cả VieNeu.
1. **Cache:** khóa `speech:{turnId}`, giữ `IMemoryCache`. Giá trị cache vẫn là `Task<byte[]>` như hiện tại; audio từ VieNeu thì lưu bằng `Task.FromResult(bytes)` để một khóa chỉ có một kiểu. Có sẵn byte thì trả `File(bytes, "audio/wav")` cùng `Cache-Control: private, max-age=86400` như hiện tại.
2. **VieNeu:**
   - `OpenAsync` trả response thì đặt `Content-Type: audio/wav` và header `X-Speech-Source: vieneu`.
   - Chép stream xuống `Response.Body`, flush sau mỗi chunk, đồng thời chép vào `MemoryStream`.
   - Stream xong trọn vẹn thì lưu byte vào cache, trượt 2 giờ. Client ngắt giữa chừng hoặc lỗi giữa chừng thì **không** lưu cache.
   - Trước khi lưu cache, **sửa lại header WAV**: VieNeu ghi kích thước RIFF và data là `0xFFFFFFFF` vì lúc stream chưa biết độ dài. Ghi lại hai trường này theo độ dài thật (RIFF = tổng − 8, data = tổng − vị trí bắt đầu data) để lần phát sau tua và hiện thời lượng đúng. Đọc header thật để tìm vị trí chunk `data`, không mặc định 44 byte.
   - Chỉ lưu cache khi audio ≤ 8 MB, để bộ nhớ không phình khi có nhiều người dùng.
   - Response đã bắt đầu gửi mà VieNeu lỗi giữa chừng thì không chuyển sang nguồn khác được nữa: chỉ kết thúc response. Client sẽ nghe hụt câu và bấm "Đọc câu hỏi" lại.
3. **Gemini TTS** (dự phòng, chủ dự án đã chốt giữ):
   - Giữ nguyên logic hiện tại: `SpeakAsync`, cache `Task<byte[]>`, 503 kèm `Retry-After`. Thêm header `X-Speech-Source: gemini`.
   - Lấy Gemini qua **một đăng ký riêng** trong `Program.cs`: một `GeminiAiService` dùng system key, dựng giống cách `CurrentUserAiConfiguration` đang làm. Không ép kiểu từ `IAiService`.
   - Chỉ chạy khi Gemini có key (`IsConfigured`) **và** người dùng đã đồng ý gửi dữ liệu cho Gemini, tức nhãn consent hiện tại (`IAiService.Provider`) có một phần tử **đúng bằng** `Gemini` sau khi tách theo `", "`. Không dùng `Contains` trên cả chuỗi, vì Phần B cho phép đặt tên provider tuỳ ý.
     - Lý do: hiện nay Gemini TTS chỉ chạy khi provider chính là Gemini, nên luôn khớp với consent. Nếu provider chính là OpenAI mà vẫn gọi Gemini TTS, câu hỏi sẽ bị gửi cho Google khi người dùng chưa đồng ý.
     - Không đủ điều kiện thì bỏ qua Gemini, đi thẳng tới bước 4.
4. Không có nguồn nào dùng được thì trả 404, để client dùng giọng của trình duyệt như hiện tại.

**Gộp request trùng (PM bổ sung 11/12):** `interview-room.js` tự tải trước giọng đọc (`prefetch`) ngay khi hiện câu hỏi. Người dùng bấm "Đọc câu hỏi" lúc VieNeu còn đang tạo thì request thứ hai **không được** gọi VieNeu hay Gemini thêm lần nữa.
- Ví dụ cách làm: ngay khi VieNeu trả header, đặt vào cache khóa `speech:{turnId}` một `Task<byte[]>` chưa xong (từ `TaskCompletionSource`). Request đến sau thì chờ task đó rồi trả cả file.
- Request đầu xong trọn vẹn thì hoàn thành task bằng byte đã sửa header. Request đầu bị ngắt hoặc lỗi thì gỡ khóa khỏi cache và cho task thất bại; request đang chờ khi đó tự chạy lại từ bước 2.
- Response đang stream từ VieNeu gửi kèm `Cache-Control: no-store`, vì header WAV lúc stream còn là `0xFFFFFFFF`. Lần sau lấy từ cache server, khi đó header đã được sửa đúng.

Bỏ ý cũ "giữ lỗi 503 của Gemini trong cache 20 giây". Lý do: theo A5 mới, trình duyệt `fetch` một lần rồi mới chọn cách phát, nên không còn lần `fetch` lại nào để chặn.

Ngôn ngữ lấy từ `Session.Language`, với `InterviewLanguage.Vietnamese` hoặc `English`. Lọc bỏ khối code bằng đúng Regex đang dùng ở endpoint.

### A5. Trình duyệt: hàm `playAudio` trong `speech.js`

- **Hiện tại:** `fetch` hết file thành blob rồi mới phát, nên phải chờ tạo xong cả câu.
- **Cần đạt:** âm thanh VieNeu bắt đầu phát trong khi server vẫn đang tạo.
- **Kết quả thử của PM (11/12, khung trình duyệt Chromium của app, VieNeu fp32, câu tiếng Việt 9 giây, 24 kHz):**
  - `new Audio(url)` phát được WAV stream có kích thước `0xFFFFFFFF`, nhưng Chromium gom khoảng 3 giây dữ liệu mới phát: `playing` ở **3,3 giây**, dù đoạn âm thanh đầu tiên tới từ 0,41 giây. Không đạt A-1.
  - Đọc `response.body` rồi đưa từng đoạn PCM vào `AudioContext`: đoạn đầu được lên lịch phát ở **0,62 giây**, phát liền mạch tới hết. Đạt A-1.
  - Mã thử nghiệm nằm ở scratchpad của PM, `stream_spike.py`.
- **Cách làm đã chốt:**
  - `fetch` một lần như hiện tại. Trường hợp response `ok`, có header `X-Speech-Source: vieneu`, `this.rate === 1`, và trình duyệt có `AudioContext` cùng `response.body.getReader`: phát dạng stream.
    - Đọc header WAV thật để lấy sample rate, số kênh, số bit và vị trí chunk `data`. Không mặc định 44 byte.
    - Đổi PCM s16le sang float rồi lên lịch từng `AudioBufferSourceNode` nối tiếp nhau.
    - Giữ lại byte lẻ ở cuối mỗi chunk để ghép vào chunk sau.
  - Các trường hợp còn lại đi nhánh blob hiện có, giữ nguyên cách xử lý lỗi (404, 503 kèm `Retry-After`, các mã `quota_daily`...).
  - Tốc độ khác 1 thì không stream. Lý do: `AudioBufferSourceNode.playbackRate` đổi cả **cao độ** giọng; nhánh blob dùng `<audio>.playbackRate` nên giữ được cao độ.
  - `stop()` phải ngắt phần đang stream: hủy reader (để server và VieNeu dừng tạo) và tắt `AudioContext` hoặc các source đã lên lịch.
  - `roomStage('speaking')` khi đoạn đầu bắt đầu phát, `roomStage('idle','speaking')` khi đoạn cuối phát xong.
  - `prefetch` đọc hết body (`arrayBuffer()`). Nếu không đọc, trình duyệt có thể dừng nhận dữ liệu giữa chừng, server không lưu được cache và VieNeu bị chiếm luồng.
  - `prefetch` gửi kèm header `X-Speech-Prefetch: 1` (PM chốt 11/12). Khi VieNeu dùng được (có `BaseUrl` và không đang tạm nghỉ), server trả 204 ngay, không tạo giọng.
    - Lý do: VieNeu ra tiếng sau khoảng 0,6 giây nên không cần tạo trước. Nếu tạo trước mà người dùng bấm nghe giữa lúc đang tạo, họ phải chờ tạo xong cả câu.
    - VieNeu tắt hoặc đang tạm nghỉ thì prefetch vẫn làm nóng Gemini như cũ.
  - **Tốc độ đọc mặc định đổi từ 0,95× sang 1×** (chủ dự án chốt 11/12), để cấu hình mặc định được phát dạng stream. Sửa `speech.js` và option `selected` trong `Views/Interviews/Room.cshtml`. Người đã lưu tốc độ khác thì giữ nguyên.
- Giữ nguyên:
  - Cơ chế `generation`: bấm dừng hoặc chuyển câu thì phải ngắt âm thanh ngay.
  - `roomStage('speaking')`.
  - Các thông báo lỗi và thử lại.
- Đổi câu "Buổi này chưa có giọng Gemini, đang dùng giọng đọc của trình duyệt." thành câu trung tính: "Chưa có giọng đọc AI, đang dùng giọng đọc của trình duyệt."

### A6. Test và tiêu chí nghiệm thu Phần A

**Test .NET** (fake `HttpMessageHandler`, theo mẫu `tests/AiInterview.Tests/AiConsentTests.cs`):

- Đã cấu hình VieNeu: trả `audio/wav` cùng `X-Speech-Source: vieneu`. Body request có đúng giọng theo `Session.Language`, `sample_rate` là 24000, `input` không còn khối code.
- Lần gọi thứ hai cùng turn lấy từ cache, handler VieNeu không bị gọi lại.
- VieNeu trả 429, 500 hoặc lỗi kết nối: chuyển sang Gemini nếu có key. Không có key thì trả 404.
- Stream bị ngắt giữa chừng thì không lưu cache. Byte được cache có header WAV đã sửa đúng độ dài.
- VieNeu lỗi kết nối: lần gọi tiếp theo trong `CooldownSeconds` không gọi handler VieNeu (dùng `TimeProvider` giả).
- `AI:Provider` là OpenAI nhưng có VieNeu: vẫn trả audio. Trước đây trường hợp này là 404.
- `AI:Provider` là OpenAI, VieNeu lỗi, Gemini có key: **không** gọi Gemini TTS, trả 404, vì người dùng chưa đồng ý gửi dữ liệu cho Gemini.
- Hai request cùng turn chạy đồng thời: handler VieNeu chỉ bị gọi một lần, cả hai đều nhận đủ audio. Request đầu bị ngắt giữa chừng thì request đang chờ tự gọi lại VieNeu và vẫn có audio.
- Response stream từ VieNeu có `Cache-Control: no-store`. Response lấy từ cache server có `Cache-Control: private, max-age=86400`.

**Test JS** (`tests/browser/speech-tts.test.cjs`):
- Nguồn `vieneu` ở tốc độ 1: phát qua `AudioContext` từ stream. Header WAV bị cắt ngang giữa hai chunk và chunk có số byte lẻ vẫn phát đúng.
- Tốc độ khác 1 hoặc nguồn `gemini`: đi nhánh blob như cũ.
- `stop()` lúc đang stream: reader bị hủy, không còn âm thanh, `generation` cũ không chạy tiếp.
- Các test cũ về 404, 503, `Retry-After` vẫn pass.
- Turn của người khác vẫn trả 404. Chưa consent vẫn trả 403. Các test cũ gọi `Speech(id, turnId, ct)` không phải sửa.

**Tiêu chí nghiệm thu**, đo trên máy dev đã chạy VieNeu fp32 và model đã nạp sẵn:

| # | Tiêu chí | Cách đo |
|---|---|---|
| A-1 | Bấm "Đọc câu hỏi" với câu khoảng 40 từ: nghe được âm thanh trong ≤ 1,5 giây | Đo bằng tab Network hoặc đồng hồ, ghi số đo vào PR |
| A-2 | Có VieNeu thì không phát sinh lượt Gemini TTS nào | Số dòng `AiRequestLogs` có `Operation = 'speech'` không tăng |
| A-3 | Tắt VieNeu thì vẫn có giọng (Gemini hoặc trình duyệt) trong ≤ 3 giây, không bị treo | Tắt server rồi bấm lại |
| A-4 | Cả hai ngôn ngữ đọc đúng giọng đã chốt ở A1 | Một buổi tiếng Việt, một buổi tiếng Anh |
| A-5 | Bấm dừng hoặc sang câu mới thì âm thanh tắt ngay | Thao tác tay |
| A-6 | Build 0 warning, toàn bộ test .NET và JS pass, quét secret pass | Lệnh kiểm chứng chung |

---

## Phần B: phỏng vấn text nhanh và tự chuyển AI

### B0. Thiết kế

- **Chuỗi provider có thứ tự**, cấu hình bằng `AI:Providers`. Ví dụ `["Gemini", "Groq", "OpenAI"]`.
  - Vẫn đọc `AI:Provider` cũ (một giá trị) để cấu hình cũ chạy như trước.
- **`FallbackAiService : IAiService`** gọi lần lượt từng provider:

| Lỗi từ provider (mã `AiServiceException.Code`) | Xử lý |
|---|---|
| `quota_daily` | Bỏ qua provider này đến **thời điểm reset tiếp theo**, rồi chuyển sang provider kế tiếp ngay. Gemini: dùng `GeminiAiService.NextQuotaReset` đã có. Provider khác: 1 giờ |
| `quota_exhausted` (tài khoản OpenAI hết tiền) | Tạm nghỉ **1 giờ**, chuyển sang provider kế tiếp ngay |
| `quota`, `unavailable`, `timeout`, `network` | Tạm nghỉ provider này **60 giây**, chuyển sang provider kế tiếp ngay |
| `invalid_response`, `truncated`, `schema_rejected`, `request_too_large` | Chuyển sang provider kế tiếp, không tạm nghỉ |
| `authentication`, `model_unavailable`, `configuration`, `invalid_request` | Tạm nghỉ **1 giờ**, ghi log Warning, chuyển sang provider kế tiếp |
| `blocked` (bị bộ lọc nội dung chặn) | **Không** chuyển. Báo lỗi như hiện tại |
| Lỗi của chính ứng dụng: `rate_limit` của `AiRequestLimiter`, `system_quota_daily`, `system_quota_monthly`, `system_concurrency`, `system_disabled`, `email_unconfirmed`, `account_locked`, `logging_unavailable`, `consent_required` | **Không** chuyển. Báo lỗi như hiện tại |
| Người dùng đóng trang hoặc hủy request (`cancellationToken` từ ngoài bị hủy) | **Không** chuyển. Ném lại `OperationCanceledException` |
| Mọi provider đều lỗi | Ném lỗi của provider cuối cùng, câu chữ giống hiện tại, dữ liệu người dùng giữ nguyên |
| Mọi provider đều đang tạm nghỉ ngay từ đầu | Vẫn thử **một lần** provider có thời điểm hết nghỉ sớm nhất. Lỗi thì ném lỗi đó. Không để người dùng bị chặn chỉ vì một lỗi tạm thời trước đó |

- **Về mã `rate_limit`:** mã này chỉ do `AiRequestLimiter` ném ra (giới hạn lượt mỗi phút của người dùng, đếm chung mọi provider), nên chuyển provider không giúp gì. Lỗi 429 từ phía nhà cung cấp thì `GeminiProtocol` và `OpenAiProtocol` đều ánh xạ sang `quota`. `OpenAiCompatibleProtocol` mới **phải làm giống vậy**, không được trả `rate_limit`, nếu không thì `FallbackAiService` không phân biệt được hai trường hợp.
- **Để chuyển nhanh:** khi chạy trong chuỗi, mỗi provider chỉ thử **tối đa 1 lần**.
  - Cách làm: `CurrentUserAiConfiguration` dựng service trong chuỗi bằng **bản sao** của options với `MaxRetries = 0` (`GeminiOptions`, `OpenAiOptions` là class có setter, chép các trường rồi `Options.Create(copy)`). **Không** sửa constructor hay vòng retry của `GeminiAiService`, `OpenAiService`.
  - `TimeoutSeconds` của từng provider giữ nguyên giá trị đã cấu hình. Chấm cả buổi (`evaluate-session`) có thể cần hơn 60 giây, nên không được hạ timeout chung.
  - **Timeout chữ đầu tiên:** với request có stream (`onText` khác null; hiện chỉ thao tác `question` ở `InterviewService` truyền `onText`, các thao tác chấm điểm thì không), `FallbackAiService` tự hủy provider nếu sau `FirstTextTimeoutSeconds` (mặc định 12) vẫn chưa nhận được delta nào. Cách làm: truyền cho provider một token nối giữa token ngoài và token hẹn giờ riêng. Khi bắt được `OperationCanceledException` mà token ngoài **chưa** bị hủy thì coi như `timeout`, rồi chuyển provider. Không sửa code của provider.
  - Chỉ dùng một provider thì giữ nguyên retry như hiện tại.
- **Không làm mất lần thử lại khi kết quả không hợp lệ.** Hiện nay nhiều lỗi `invalid_response` đến từ hàm `validate` của ứng dụng, ví dụ câu hỏi gần trùng câu cũ (`QuestionPlanning.IsNearDuplicate`), và được sửa nhờ Gemini tự thử lại tối đa 3 lần kèm câu nhắc "A prior attempt could not complete or validate...". Đặt `MaxRetries = 0` thì mất cơ chế này. Cách bù:
  - Chuỗi có **ngân sách tối đa `max(3, số thành viên)` lần thử** cho một lần gọi.
  - Gặp `invalid_response` hoặc `truncated` thì chuyển sang provider kế tiếp; đi hết danh sách mà vẫn còn ngân sách thì quay lại từ đầu, bỏ qua provider đang tạm nghỉ.
  - Từ lần thử thứ hai trở đi, `FallbackAiService` tự thêm đúng câu nhắc trên vào cuối `SystemInstruction` bằng `request with { SystemInstruction = ... }` (`AiRequest` là record). Không sửa code của provider.
  - Mỗi lần thử vẫn được tính vào hạn mức của người dùng như hiện nay. Ngân sách 3 lần bằng đúng số lần Gemini đang thử hiện tại, nên không tốn thêm lượt.
- **Thành viên của chuỗi** chỉ gồm các provider đã có key (`IsConfigured`). Nhãn `Provider` cũng chỉ ghép tên những provider này. `IsConfigured` của chuỗi đúng khi có ít nhất một thành viên.
- **Stream câu hỏi:** trước khi chuyển provider, gọi `onText("")`. Hợp đồng `IAiService` đã quy định delta rỗng nghĩa là xóa phần chữ đang hiện. Client sẽ xóa câu hỏi đang hiện dở và hiện lại từ provider mới.
- **Trạng thái tạm nghỉ** lưu trong một singleton `AiProviderHealth`, dùng `ConcurrentDictionary<string, DateTimeOffset>`, cùng cách `SpeechExhausted` trong `GeminiAiService`. Chỉ cần cho một tiến trình, đúng như ghi chú của `AiRequestLimiter`.
- **Giới hạn lượt dùng:**
  - Mỗi lần thử ở mỗi provider vẫn đi qua `AiRequestLimiter.ReserveAsync` như hiện tại, nên `AiRequestLogs.Provider` ghi đúng provider thật đã gọi.
  - **Không đổi** cách tính hạn mức người dùng.
- **`Provider` của chuỗi:**
  - Là nhãn ghép các provider bằng `", "`, ví dụ `"Gemini, Groq, OpenAI"`.
  - Nhãn này dùng cho consent và cho `Session.AiProvider`.
  - Chủ dự án đổi danh sách provider thì người dùng được hỏi đồng ý lại. Cơ chế `PreviousProvider` đã có sẵn, nên đây là hành vi đúng về quyền riêng tư.
  - Hai cột `AspNetUsers.AiConsentProvider` và `Sessions.AiProvider` đang giới hạn 20 ký tự, phải nới lên 100 bằng một migration.
- **`Model` của chuỗi:** `InterviewService` (dòng `Model = ai.Model` khi lưu `Evaluation`) và `WeakPracticeService` (khi lưu `PracticeAttempt`) đọc giá trị này **sau** khi gọi AI xong.
  - Trả `"{tên provider}/{model}"` của thành viên vừa thành công gần nhất, ví dụ `Groq/llama-3.3-70b-versatile`. Chưa có lần nào thành công thì trả của thành viên đầu tiên.
  - Ba cột `Model` đều giới hạn 120 ký tự: tên provider tối đa 20 ký tự, nên model tối đa 99 ký tự.
  - `IAiService` được đăng ký `Scoped`, nên giá trị này chỉ thuộc về request hiện tại.
- **`MaximumCallDuration` của chuỗi** bằng ngân sách số lần thử nhân với `MaximumCallDuration` lớn nhất trong các thành viên (đã dùng `MaxRetries = 0`). `InterviewService` dùng giá trị này để khoá buổi (`BusyUntil`), `WeakPracticeService` nhân đôi giá trị này. Đặt thấp hơn thời gian chạy thật thì một request khác có thể chen vào buổi đang được chấm.
- **Provider kiểu OpenAI (`OpenAiCompatibleService`):**
  - Mỗi mục cấu hình gồm `Name`, `BaseUrl`, `ApiKey`, `Model`, `TimeoutSeconds`, `MaxRequestsPerMinute`.
  - `Name` chỉ gồm chữ, số và gạch ngang, dài tối đa 20 ký tự, không trùng nhau và không được trùng `Gemini` hay `OpenAI`. Tên này được ghi vào cột `AiRequestLogs.Provider` (tối đa 40 ký tự) và hiện ở trang thống kê lượt AI.
  - `Model` được phép có `/` và `:`, ví dụ `openai/gpt-oss-120b` của Groq hay `...:free` của OpenRouter, tối đa 99 ký tự. Regex của `OpenAiService` hiện không cho hai ký tự này, nên không chép nguyên regex đó.
  - Gọi `POST {BaseUrl}/chat/completions`, `response_format: { type: "json_schema", json_schema: { name, strict: true, schema } }`, có `stream: true` và `stream_options: { include_usage: true }` khi có `onText`.
  - Đi qua `AiRequestLimiter` giống hệt `OpenAiService`: `EnterCall`, `ReserveAsync`, `MarkDispatchedAsync`, ghi log trong `finally`.
  - Schema của dự án dùng `minItems`, `maxItems`, `maxLength`, `minimum`, `maximum`, `enum` (xem `AiPrompts.cs`, `EvidenceContract.cs`). Chế độ strict của nhiều nhà cung cấp không hỗ trợ đủ các từ khoá này và trả 400.
  - Provider từ chối `json_schema` thì thử lại một lần với `{ type: "json_object" }` và đưa schema vào system prompt. Lần thử này nằm **bên trong** `OpenAiCompatibleService`, không tính vào ngân sách của chuỗi.
  - Vẫn bị từ chối thì ném `invalid_request`, chuỗi sẽ tạm nghỉ provider này 1 giờ.
  - Kết quả luôn qua `StructuredOutputValidator.IsValid` cộng với `validate`, như các provider hiện có.
  - Dùng được cho Groq (`https://api.groq.com/openai/v1`), Cerebras (`https://api.cerebras.ai/v1`), OpenRouter (`https://openrouter.ai/api/v1`).
  - **Kiểm tra tài liệu hiện hành của từng nhà cung cấp** về model nào hỗ trợ `json_schema` strict trước khi chọn model mặc định.
- **Tăng tốc Gemini:**
  - Thêm `GeminiOptions.QuestionThinkingLevel`, gửi trong `generationConfig.thinkingConfig.thinkingLevel`. **Mặc định rỗng** (chủ dự án chốt 11/12): `gemini-3.1-flash-lite` mặc định đã là `minimal`, gửi `low` có thể chậm hơn, còn model Gemini 2.5 báo lỗi khi nhận trường này. Người vận hành dùng Gemini 3 Flash có thể tự đặt `minimal`.
  - **Chỉ áp dụng cho thao tác tạo câu hỏi**, tức `request.Operation` là `question` hoặc `practice-variant`. Các thao tác chấm điểm (`evaluate-answer`, `evaluate-session`, `practice-answer`) và phân tích (`skill-gap`, `cv-analysis`) giữ nguyên như hiện tại, vì giảm suy nghĩ có thể làm điểm kém chính xác.
  - **Kiểm tra tên trường và giá trị hợp lệ trong tài liệu Gemini API hiện hành** cho dòng model đang dùng.
  - Giá trị rỗng thì không gửi trường này.
- **Người dùng cuối không cấu hình gì.** Người vận hành đặt key và thứ tự chuỗi một lần:
  - Máy dev: chạy `Configure.ps1`, lưu vào user-secrets.
  - Máy chủ: biến môi trường, ví dụ `AI__Providers__0=Gemini`, `AI__Providers__1=Groq`, `OpenAiCompatible__Endpoints__0__Name=Groq`, `OpenAiCompatible__Endpoints__0__ApiKey=...`.

### B1. Danh sách file

**Được sửa hoặc tạo:**

| File | Việc |
|---|---|
| `src/AiInterview.Infrastructure/AI/AiProviderOptions.cs` | Thêm `Providers` (danh sách), giữ `Provider` |
| `src/AiInterview.Infrastructure/AI/FallbackAiService.cs` (mới) | Chuỗi provider, xem B0 |
| `src/AiInterview.Infrastructure/AI/AiProviderHealth.cs` (mới) | Singleton lưu trạng thái tạm nghỉ |
| `src/AiInterview.Infrastructure/AI/OpenAiCompatibleOptions.cs` (mới) | Danh sách endpoint kiểu OpenAI |
| `src/AiInterview.Infrastructure/AI/OpenAiCompatibleService.cs` (mới) | Gọi `chat/completions`, stream SSE |
| `src/AiInterview.Infrastructure/AI/OpenAiCompatibleProtocol.cs` (mới) | Đọc SSE và usage, ánh xạ lỗi HTTP sang mã `AiServiceException` giống `OpenAiProtocol` |
| `src/AiInterview.Infrastructure/AI/GeminiOptions.cs` | Thêm `QuestionThinkingLevel` |
| `src/AiInterview.Infrastructure/AI/GeminiAiService.cs` | **Chỉ** `BuildMessage`, thêm `thinkingConfig` cho thao tác tạo câu hỏi. Không đụng vòng retry, constructor hay `SpeakAsync` |
| `src/AiInterview.Web/Services/CurrentUserAiConfiguration.cs` | Dựng `FallbackAiService` từ `AI:Providers`, các thành viên dùng bản sao options với `MaxRetries = 0`. Chỉ một provider thì trả thẳng service đó như hiện tại |
| `src/AiInterview.Web/Program.cs` | Chỉ khối AI: kiểm tra `AI:Providers`, `Configure<OpenAiCompatibleOptions>`, `AddHttpClient` cùng `RedactLoggedHeaders(["Authorization"])`, đăng ký `AiProviderHealth` |
| `src/AiInterview.Web/appsettings.json` | Section `"AI": { "Provider": "Gemini", "Providers": [] }` và `"OpenAiCompatible": { "Endpoints": [] }`, key để rỗng |
| `src/AiInterview.Infrastructure/Persistence/AppDbContext.cs` | **Chỉ** hai dòng `HasMaxLength(20)` của `AiConsentProvider` và `AiProvider`, đổi thành 100 |
| `src/AiInterview.Infrastructure/Persistence/Migrations/<timestamp>_WidenAiProviderLabel.cs` (mới, kèm `.Designer.cs`) và `AppDbContextModelSnapshot.cs` | Tạo bằng lệnh ở mục "Tạo migration" bên dưới, không sửa tay |
| `Configure.ps1` | Cho nhập thứ tự chuỗi và key của từng provider. Lưu vào user-secrets như cách đang làm. Enter vẫn phải giữ nguyên giá trị cũ |
| `tests/scripts/SecretStore.Tests.ps1` | Chỉ sửa nếu đổi câu hỏi nhập làm test cũ hỏng. File này chạy thật `Configure.ps1` với `Read-Host` giả: prompt có chữ `API key` nhận key giả, prompt khác nhận chuỗi rỗng |
| `docs/AI-SETTINGS.vi.md` | Bảng cấu hình `AI:Provider` và bảng "đặt key ở đâu": thêm `AI:Providers`, `OpenAiCompatible`, biến môi trường cho máy chủ |
| `tests/AiInterview.Tests/FallbackAiServiceTests.cs` (mới) | Dùng fake `IAiService`, không gọi HTTP |
| `tests/AiInterview.Tests/OpenAiCompatibleProtocolTests.cs` (mới) | Dùng fake `HttpMessageHandler` |
| `tests/AiInterview.Tests/GeminiProtocolTests.cs` | Thêm test body request có `thinkingConfig` |
| `docs/AI-CONFIGURATION.vi.md` | Mục mới "Chuỗi AI dự phòng": cấu hình, thứ tự đề xuất, lưu ý quyền riêng tư, bước chạy migration trên máy chủ. Trong mục "Chuyển Gemini hoặc OpenAI", sửa câu "Ứng dụng không tự gửi nội dung sang nhà cung cấp khác khi gặp lỗi" vì câu này không còn đúng khi bật chuỗi |

**Không được đụng:** `AiRequestLimiter.cs` (cách tính hạn mức), `OpenAiService.cs`, `OpenAiProtocol.cs`, `GeminiProtocol.cs`, `InterviewService.cs`, `WeakPracticeService.cs`, `AnswerEvaluator.cs`, các prompt và schema, các view, `interview-room.js`, `speech.js`, và mọi file của Phần A.

Nếu thấy buộc phải sửa một file trong danh sách này, dừng lại và hỏi chủ dự án.

**Tạo migration:**

```powershell
dotnet tool restore
dotnet build AiInterview.sln -c Release --nologo -v q
$env:ConnectionStrings__DefaultConnection="Server=(localdb)\AiInterviewDev;Database=AiInterview_Test_Migration;Trusted_Connection=True;TrustServerCertificate=True"
dotnet ef migrations add WidenAiProviderLabel --project src/AiInterview.Infrastructure --startup-project src/AiInterview.Web --configuration Release --no-build
Remove-Item Env:ConnectionStrings__DefaultConnection
```

- Dùng `--configuration Release --no-build` sau khi đã build. Dự án từng gặp trường hợp `dotnet ef` tự build làm hỏng build tăng dần, ra hàng nghìn lỗi Razor `RZ1021` ở những view không sửa. Gặp lỗi đó thì chạy `dotnet build-server shutdown` rồi build lại với `--no-incremental`.

- `DesignTimeDbContextFactory` báo lỗi khi thiếu connection string, kể cả với `migrations add` vốn không kết nối DB. Biến môi trường ở trên trỏ vào một tên DB test, để không ai lỡ tay áp migration lên DB thật.
- dotnet-ef 8.0.31 đã khai báo trong `.config/dotnet-tools.json`.
- **Migration không tự áp ở mọi nơi.** Chỉ môi trường Development (`Database:AutoMigrate=true` trong `appsettings.Development.json`) và test SQL tự áp. Máy chủ phải chạy `.\Run.ps1 -MigrateOnly` trước khi khởi động bản mới. Chưa áp migration mà đã bật chuỗi thì lưu đồng ý với nhãn dài hơn 20 ký tự sẽ lỗi. Ghi bước này vào mô tả PR và tài liệu.

### B2. Thứ tự làm

1. **Gemini `QuestionThinkingLevel`.** Làm và đo trước, vì đây là thay đổi nhỏ nhất. Ghi thời gian đến chữ đầu tiên của câu hỏi, trước và sau khi đổi.
2. `OpenAiCompatibleService` cùng protocol và test.
3. `AiProviderHealth` và `FallbackAiService` cùng test.
4. Nối vào `CurrentUserAiConfiguration` và `Program.cs`, viết migration.
5. `Configure.ps1` và tài liệu.

### B3. Test và tiêu chí nghiệm thu Phần B

**Test `FallbackAiServiceTests`** dùng fake provider trả kết quả hoặc ném `AiServiceException` theo mã:

- Provider đầu ném `quota_daily`: kết quả lấy từ provider thứ hai. Lần gọi sau **không** gọi provider đầu nữa cho đến khi qua giờ reset (dùng `TimeProvider` giả).
- Ném `timeout`: chuyển ngay, tạm nghỉ 60 giây, sau 60 giây thì thử lại provider đầu.
- Ném `quota_exhausted`, `authentication` hoặc `invalid_request`: chuyển ngay, tạm nghỉ 1 giờ.
- Hai thành viên, `validate` từ chối kết quả của provider đầu: provider thứ hai nhận `SystemInstruction` có thêm câu nhắc "A prior attempt...". Cả hai đều bị từ chối thì lần thử thứ ba quay lại provider đầu. Không có lần thử thứ tư.
- Mọi thành viên đang tạm nghỉ: chỉ gọi đúng một lần, vào provider hết nghỉ sớm nhất.
- `Model` trả `"{tên}/{model}"` của thành viên vừa thành công.
- Ném `blocked`, `rate_limit` hoặc `system_quota_daily`: **không** gọi provider thứ hai.
- Token ngoài bị hủy: ném lại `OperationCanceledException`, không gọi provider thứ hai.
- Có `onText` mà provider đầu không gửi delta nào trong `FirstTextTimeoutSeconds`: provider đầu bị hủy, kết quả lấy từ provider thứ hai.
- Mọi provider đều lỗi: ném lỗi của provider cuối, `onText("")` đã được gọi trước mỗi lần chuyển.
- `MaximumCallDuration` bằng ngân sách lần thử nhân với giá trị lớn nhất của các thành viên. `Provider` là nhãn ghép, chỉ gồm provider đã có key.
- Trong chuỗi, Gemini bị lỗi `timeout` thì chỉ gửi **một** request HTTP, vì đã dùng bản sao options với `MaxRetries = 0`. Kiểm bằng fake `HttpMessageHandler` đếm số lần gọi.
- Cấu hình chỉ một provider: `CurrentUserAiConfiguration` trả đúng service đơn như trước. Các test cũ của Gemini và OpenAI vẫn pass.

**Test `OpenAiCompatibleProtocolTests`:**

- URL đúng `BaseUrl + /chat/completions`, có header `Authorization: Bearer`, body có `json_schema`.
- 429 ánh xạ thành `quota`, **không bao giờ** thành `rate_limit`. 429 có thông báo hết lượt theo ngày ánh xạ thành `quota_daily` nếu provider trả dấu hiệu rõ ràng. 401 thành `authentication`. 5xx thành `unavailable`.
- Đọc stream SSE ghép đúng nội dung. Usage được ghi vào log.
- `json_schema` bị từ chối thì thử lại một lần bằng `json_object`.

**Tiêu chí nghiệm thu:**

| # | Tiêu chí | Cách đo |
|---|---|---|
| B-1 | Có thinking thấp: thời gian đến chữ đầu tiên của câu hỏi không chậm hơn mốc cũ, và ghi số đo trước/sau vào PR | Đo 5 lần mỗi cấu hình, so trung vị |
| B-2 | Provider đầu hết lượt (giả lập bằng key sai quota hoặc fake): người dùng vẫn nhận câu hỏi, không thấy thông báo lỗi, thời gian chờ thêm ≤ 1 giây cộng với thời gian của provider dự phòng | Test tự động và thử tay |
| B-3 | Sau khi provider đầu báo hết lượt theo ngày, các request sau không gọi lại nó | `AiRequestLogs` không có dòng mới của provider đó |
| B-4 | Mọi provider lỗi: thông báo giống hiện tại, câu trả lời và bản nháp còn nguyên | Thử tay |
| B-5 | Cấu hình cũ (chỉ `AI:Provider`) chạy y như trước | Toàn bộ test cũ pass |
| B-6 | Không có key nào trong repo, log hay commit | `Test-SourceSecrets.ps1` pass, header `Authorization` bị che khi log |
| B-7 | Build 0 warning, toàn bộ test .NET, JS và test script pass | Lệnh kiểm chứng chung, cộng `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\scripts\SecretStore.Tests.ps1` |

---

## 4. Kiểm chứng thật, sau khi test tự động đã pass

- Chạy web với DB test `AiInterview_Test_*` (đặt chuỗi kết nối bằng user-secrets hoặc biến môi trường, **không** sửa `appsettings.json` để trỏ tới DB thật).
- **Phần A:** mở một buổi có sẵn, bấm "Đọc câu hỏi" và đo A-1 đến A-5. Không cần gọi AI để tạo câu hỏi mới.
- **Phần B:** dùng key của chính bạn và tạo một buổi ngắn.
  - Giả lập provider đầu bị lỗi bằng một key sai đặt ở đầu chuỗi. Cách này kiểm nhánh `authentication` (tạm nghỉ 1 giờ), không phải nhánh hết lượt. Nhánh hết lượt (B-2, B-3) đã được kiểm bằng test tự động.
  - Kiểm B-4 bằng cách để mọi provider dùng key sai.
  - Kiểm lại trang đồng ý: sau khi đổi sang chuỗi, người dùng cũ được hỏi đồng ý lại, và trang hiện đủ tên các provider.
- Ghi số đo, ảnh chụp và các lệnh đã chạy vào mô tả PR.

## 5. Việc cố ý chưa làm, để sau

- Ghi provider đã chấm điểm cho **từng câu**, để so tiến bộ khi model khác nhau chấm hơi lệch nhau. Muốn làm thì cần sửa entity và view nên cần duyệt riêng.
- Gửi song song cho nhiều provider và lấy kết quả về trước. Cách này nhanh hơn nhưng tốn gấp đôi lượt dùng.
- Chạy VieNeu trên GPU hoặc server riêng cho nhiều người dùng cùng lúc. CPU fp32 chỉ xử lý 1 luồng; quá tải thì tự lùi về Gemini rồi giọng của trình duyệt.
- Tự thử lại, có chờ giữa các lần, cho endpoint OpenAI-compatible khi gặp lỗi tạm thời (429 theo phút, 503, lỗi mạng).
  - Hiện endpoint loại này không có `MaxRetries`. Khi chỉ có một endpoint (ví dụ chỉ Groq), gặp 429 là báo lỗi ngay.
  - Muốn làm thì sửa `OpenAiCompatibleEndpoint`, `OpenAiCompatibleService`, `MaximumCallDuration`, `Configure.ps1` và tài liệu.
- Tạm nghỉ VieNeu khi kết nối bị **timeout**, không chỉ khi bị từ chối kết nối. Áp dụng khi VieNeu đặt trên máy khác và gói tin bị chặn: hiện mỗi lần bấm phải chờ `StartTimeoutSeconds` (5 giây) mới lùi về nguồn khác.
- Thông báo nhỏ "Đang dùng AI dự phòng" trên giao diện. Muốn làm thì phải sửa `interview-room.js`, nằm ngoài phạm vi.
