> **Cập nhật 10/11/2026:** xem [đối chiếu bảo mật](SECURITY-REVIEW-2026-11-10.vi.md). Cấu hình bí mật hiện lưu bằng user-secrets ngoài source; ZIP mới không kèm mật khẩu/email/key. Những ghi nhận kiểm thử theo ngày cũ bên dưới là lịch sử, không xác nhận cho bản hiện tại.

# Chọn nhà cung cấp AI và giọng đọc

## Chuyển Gemini hoặc OpenAI

> **Cập nhật 04/12/2026:** người dùng không nhập key trên web; trang **Cài đặt AI** đã bỏ. Toàn bộ website dùng một kết nối AI chung do người vận hành đặt. Người dùng xác nhận email và đồng ý gửi dữ liệu một lần trước khi dùng AI. Xem [AI trong InterviewLab](AI-SETTINGS.vi.md).

Các bước dưới đây dành cho người vận hành. Không ghi giá trị key thật vào tài liệu hay tin nhắn.

1. Trong thư mục có `AiInterview.sln`, chạy `Configure.ps1`.
2. Ở câu hỏi nhà cung cấp, nhập `OpenAI` hoặc `Gemini`. Enter giữ lựa chọn hiện tại; source mới mặc định dùng Gemini.
3. Nhập API key của đúng nhà cung cấp. Key được nhập ẩn; Enter giữ key đã có của **nhà cung cấp vừa chọn**. Key của nhà cung cấp khác không bị xóa và không được dùng thay thế.
4. Enter ở mật khẩu mẫu và connection string nếu muốn giữ nguyên tài khoản/kết nối hiện có. Chọn model được tài khoản của bạn cấp quyền.
5. Khởi động lại ứng dụng. Đăng nhập tài khoản sinh viên đã xác nhận email, đồng ý gửi dữ liệu cho đúng nhà cung cấp vừa chọn, rồi chạy một buổi ngắn với dữ liệu mẫu trước khi dùng CV cá nhân.

| Cấu hình | Gemini | OpenAI |
|---|---|---|
| `AI:Provider` | `Gemini` | `OpenAI` |
| Key | `Gemini:ApiKey` | `OpenAI:ApiKey` |
| Model | `Gemini:Model` | `OpenAI:Model` |
| Model mặc định | `gemini-3.1-flash-lite` | `gpt-4.1-mini` |
| Lấy key | [Google AI Studio](https://aistudio.google.com/apikey) | [OpenAI API keys](https://platform.openai.com/settings/organization/api-keys) |

`gpt-4.1-mini` có tài liệu chính thức tại [OpenAI Docs](https://developers.openai.com/api/docs/models/gpt-4.1-mini). Hạn mức, quyền truy cập và phí cần kiểm tra trên tài khoản của bạn. Phạm vi gọi API thật đã thực hiện được ghi trong [VERIFICATION.md](VERIFICATION.md). Bộ test adapter chỉ chứng minh xử lý giao thức, không chứng minh độ hay hoặc độ ổn định của model trong mọi buổi phỏng vấn.

Trên máy chủ, đặt các giá trị này bằng biến môi trường `AI__Provider`, `Gemini__ApiKey`, `Gemini__Model` (hoặc `OpenAI__...`). `AiQuota:SystemKeyEnabled=false` tắt mọi thao tác AI; `AiQuota:RequireConfirmedEmail` (mặc định `true`) bắt tài khoản tự đăng ký xác nhận email mới dùng AI; tài khoản do seed hoặc Admin tạo không cần. Website công khai cần bật SMTP theo [hướng dẫn email](EMAIL.vi.md).

Việc đổi nhà cung cấp không xóa lịch sử học tập. Khi chỉ đặt `AI:Provider`, ứng dụng không tự gửi nội dung sang nhà cung cấp khác khi gặp lỗi. Khi bật [chuỗi AI dự phòng](#chuỗi-ai-dự-phòng), ứng dụng tự chuyển sang nhà cung cấp kế tiếp trong chuỗi mà người dùng đã đồng ý. Sau khi đổi, mỗi tài khoản được hỏi đồng ý một lần cho nhà cung cấp mới trước khi gửi dữ liệu, kể cả khi tiếp tục buổi đang dở.

Bản bàn giao không chứa cấu hình bí mật. Script cấu hình lưu vào .NET user-secrets ngoài source; biến môi trường ưu tiên cao hơn. Bảng `UserAiSettings` của bản cũ còn trong database nhưng không được dùng. Không chia sẻ file local cũ, thư mục UserSecrets, key ring hoặc backup database.

## Chuỗi AI dự phòng

Chuỗi AI dự phòng cho phép đặt nhiều nhà cung cấp theo thứ tự. Nhà cung cấp đầu hết lượt, lỗi hoặc chậm thì ứng dụng chuyển ngay sang nhà cung cấp kế tiếp; người dùng vẫn nhận câu hỏi và không phải cấu hình gì.

### Cấu hình

- Máy phát triển: chạy `Configure.ps1`, ở câu hỏi "Chuoi AI du phong" nhập thứ tự, ví dụ `Gemini,Groq,OpenAI`, rồi nhập key của từng tên. Với tên không phải `Gemini` hay `OpenAI`, script hỏi thêm địa chỉ API và model (Groq, Cerebras, OpenRouter có sẵn địa chỉ mặc định). Enter giữ giá trị cũ, `-` tắt chuỗi.
- Máy chủ: đặt bằng biến môi trường, không ghi key vào `appsettings*.json`:

```powershell
$env:AI__Providers__0 = "Gemini"
$env:AI__Providers__1 = "Groq"
$env:OpenAiCompatible__Endpoints__0__Name = "Groq"
$env:OpenAiCompatible__Endpoints__0__BaseUrl = "https://api.groq.com/openai/v1"
$env:OpenAiCompatible__Endpoints__0__Model = "openai/gpt-oss-120b"
$env:OpenAiCompatible__Endpoints__0__ApiKey = "<key của bạn>"
```

| Cấu hình | Ý nghĩa |
|---|---|
| `AI:Providers` | Thứ tự chuỗi. Mỗi tên là `Gemini`, `OpenAI` hoặc `Name` của một endpoint. Rỗng thì dùng `AI:Provider` như trước |
| `OpenAiCompatible:Endpoints` | `Name`, `BaseUrl` (https), `ApiKey`, `Model`, `TimeoutSeconds` (mặc định 90), `MaxRequestsPerMinute` (mặc định 20) |
| `AI:FirstTextTimeoutSeconds` | Mặc định 12. Khi tạo câu hỏi, nhà cung cấp chưa trả chữ nào sau số giây này thì chuyển sang nhà cung cấp kế tiếp. Ngoại lệ: khi endpoint kiểu OpenAI phải dùng chế độ JSON không stream, đồng hồ này không áp dụng, giới hạn là `TimeoutSeconds` của endpoint |
| `Gemini:QuestionThinkingLevel` | Mức suy nghĩ của Gemini khi tạo câu hỏi. Mặc định rỗng: không gửi, model dùng mức mặc định của nó (`gemini-3.1-flash-lite` mặc định là `minimal`). Dùng Gemini 3 Flash có thể đặt `minimal` để nhanh hơn. Gemini 2.5 phải để rỗng |

- Chỉ tên đã có key mới vào chuỗi. Chuỗi chỉ còn Gemini hoặc OpenAI có key thì ứng dụng chạy như cấu hình một nhà cung cấp, giữ số lần tự thử lại như cũ.
- Chuỗi chỉ còn một endpoint kiểu OpenAI có key thì endpoint đó vẫn chạy trong chuỗi một thành viên. Endpoint loại này không tự thử lại khi gặp lỗi tạm thời; chuỗi chỉ thử lại khi kết quả sai cấu trúc hoặc bị cắt, tối đa 3 lần gọi, tính cả lần đầu. Mỗi lần gọi có thể gồm 2 request (và tính 2 lượt hạn mức) khi endpoint từ chối `json_schema` rồi phải thử lại bằng `json_object`.
- Sai tên, trùng tên hoặc nhãn ghép dài quá 100 ký tự thì ứng dụng báo lỗi ngay khi khởi động.
- Trong chuỗi, mỗi nhà cung cấp chỉ thử một lần cho mỗi lượt. Cả chuỗi thử tối đa 3 lần (hoặc bằng số nhà cung cấp nếu nhiều hơn); từ lần thứ hai, yêu cầu có thêm câu nhắc trả JSON đầy đủ. Mỗi lần thử vẫn tính vào hạn mức của người dùng như trước.

### Thứ tự đề xuất

`Gemini, Groq, OpenAI`: Gemini làm chính, Groq trả lời nhanh khi Gemini hết lượt, OpenAI trả phí ở cuối. Trước khi chọn model, kiểm tra tài liệu hiện hành của từng nhà cung cấp:

- **Groq** (`https://api.groq.com/openai/v1`): theo [tài liệu Structured Outputs](https://console.groq.com/docs/structured-outputs), `json_schema` strict có ở `openai/gpt-oss-20b`, `openai/gpt-oss-120b`, `qwen/qwen3.8-27b`, và chưa hỗ trợ stream. Khi bị từ chối, ứng dụng tự thử lại một lần ở chế độ `json_object` không stream, nên câu hỏi hiện ra một lần thay vì chạy từng chữ, và lượt đó tính hai lần gọi.
- **Cerebras** (`https://api.cerebras.ai/v1`): theo [tài liệu](https://inference-docs.cerebras.ai/capabilities/structured-outputs), strict có ở `gpt-oss-120b` và không hỗ trợ `minItems`, `maxItems` mà schema của ứng dụng dùng, nên cũng thường đi qua lần thử `json_object`.
- **OpenRouter** (`https://openrouter.ai/api/v1`): hỗ trợ phụ thuộc từng model và từng nhà cung cấp phía sau. Lọc model theo `supported_parameters=structured_outputs` ([tài liệu](https://openrouter.ai/docs/features/structured-outputs)).
- **Gemini**: `QuestionThinkingLevel` mặc định rỗng nên không gửi gì. Chỉ đặt giá trị với model Gemini 3 trở lên, ví dụ `minimal` cho Gemini 3 Flash để tạo câu hỏi nhanh hơn. Model Gemini 2.5 báo lỗi khi nhận trường này, nên phải để rỗng. Theo [tài liệu thinking](https://aistudio.google.com/docs/thinking), `gemini-3.1-flash-lite` mặc định đã ở mức `minimal`.

Kết quả luôn được kiểm tra theo schema của ứng dụng dù nhà cung cấp dùng chế độ nào.

### Khi nào chuyển nhà cung cấp

| Lỗi | Xử lý |
|---|---|
| Hết lượt theo ngày | Bỏ qua nhà cung cấp đó tới giờ reset (Gemini: nửa đêm giờ Thái Bình Dương; nhà cung cấp khác: 1 giờ) |
| Hết tín dụng | Tạm nghỉ 1 giờ |
| Key sai, model sai, cấu hình sai, yêu cầu bị từ chối | Tạm nghỉ 1 giờ, ghi log Warning |
| Giới hạn lượt theo phút, dịch vụ bận, quá thời gian, mất mạng | Tạm nghỉ 60 giây |
| Kết quả sai cấu trúc hoặc bị cắt | Chuyển ngay, không tạm nghỉ |
| Bộ lọc nội dung chặn, hạn mức của người dùng trong ứng dụng, chưa đồng ý, lỗi cơ sở dữ liệu | Không chuyển, báo lỗi như trước |

Mọi nhà cung cấp đều lỗi thì người dùng nhận thông báo lỗi của nhà cung cấp cuối, câu trả lời và bản nháp vẫn giữ. Mọi nhà cung cấp đang tạm nghỉ thì ứng dụng vẫn thử một lần nhà cung cấp hết nghỉ sớm nhất. Trạng thái tạm nghỉ chỉ lưu trong bộ nhớ của tiến trình, khởi động lại thì xóa.

### Quyền riêng tư

- Trang đồng ý hiện tên mọi nhà cung cấp trong chuỗi, ví dụ "Gemini, Groq, OpenAI". Dữ liệu chỉ gửi cho nhà cung cấp đang trả lời lượt đó, nhưng có thể là bất kỳ tên nào trong chuỗi.
- Đổi danh sách hoặc thứ tự chuỗi thì người dùng được hỏi đồng ý lại.
- Chỉ đưa vào chuỗi nhà cung cấp có điều khoản dữ liệu mà đơn vị vận hành chấp nhận, nhất là gói miễn phí.
- Trang **Sử dụng AI theo ngày** ghi đúng nhà cung cấp đã gọi. Điểm đã chấm lưu model dạng `Groq/openai/gpt-oss-120b`.

### Cập nhật máy chủ

Bản này có migration `WidenAiProviderLabel`, nới cột `AspNetUsers.AiConsentProvider` và `Sessions.AiProvider` từ 20 lên 100 ký tự. Chạy `.\Run.ps1 -MigrateOnly` trước khi khởi động bản mới. Chưa áp migration mà bật chuỗi thì lưu đồng ý với nhãn dài hơn 20 ký tự sẽ lỗi.

## Khi AI lỗi giữa buổi

Câu trả lời đã được xác nhận lưu và các lượt chấm thành công vẫn giữ trong database. Nếu hết tín dụng hoặc chạm giới hạn chi tiêu, kiểm tra mục thanh toán/hạn mức của nhà cung cấp và xử lý trước khi thử lại; thử liên tục không khôi phục hạn mức. Nếu gọi quá nhanh, dịch vụ đang bận hoặc mạng bị gián đoạn, chờ theo thông báo rồi dùng nút thử lại ngay trong buổi đang dở.

Web không còn nút kiểm tra kết nối. Khi người dùng báo lỗi AI, người vận hành kiểm tra key, model, hạn mức của tài khoản nhà cung cấp và trang **Sử dụng AI theo ngày** (`/AiUsage`), rồi thử một buổi ngắn.

OpenAI có thể trả HTTP 200 để bắt đầu luồng nhưng gửi lỗi trong luồng thay vì nội dung. Lỗi `credit_balance_exhausted` / `insufficient_quota` cần kiểm tra Billing/Limits trên OpenAI Platform; không xử lý như dịch vụ tạm ngừng. Xem [mã lỗi OpenAI](https://developers.openai.com/api/docs/guides/error-codes).

## Chọn giọng đọc tiếng Việt hoặc tiếng Anh

Nút **Đọc câu hỏi** lấy giọng theo thứ tự: VieNeu-TTS chạy trên máy chủ, rồi Gemini TTS, rồi giọng đọc của trình duyệt. Nguồn đầu tiên dùng được sẽ đọc; người dùng không phải cấu hình gì.

1. **VieNeu-TTS** ([mã nguồn](https://github.com/pnnbao97/VieNeu-TTS), Apache-2.0) đọc tiếng Việt, tiếng Anh và câu chen Anh–Việt. Dịch vụ chạy riêng trên máy chủ, không gửi câu hỏi ra ngoài và không tính vào hạn mức AI. Ở tốc độ 1× (mặc định) trình duyệt phát ngay trong lúc VieNeu đang tạo; ở tốc độ khác trình duyệt chờ tạo xong rồi mới phát, để giữ đúng cao độ giọng. VieNeu không tạo trước (prefetch), chỉ tạo khi cần đọc: bấm **Đọc câu hỏi**, hoặc câu mới hiện ra khi đã bật **Tự đọc câu mới**; giọng Gemini thì được tạo sẵn khi câu hỏi hiện ra ở chế độ trả lời bằng giọng nói, nếu lúc đó VieNeu tắt hoặc đang tạm ngừng.
2. **Gemini TTS** chỉ dùng khi VieNeu tắt, bận hoặc lỗi, máy chủ có key Gemini, **và** người dùng đã đồng ý gửi dữ liệu cho Gemini (Gemini nằm trong nhà cung cấp hoặc chuỗi AI dự phòng đang dùng). Mỗi câu tốn một lượt Gemini. Khi nhà cung cấp là OpenAI, ứng dụng không gửi câu hỏi cho Gemini TTS.
3. **Giọng đọc của trình duyệt** dùng khi không có hai nguồn trên. Trong phòng luyện, mở **Giọng đọc và tốc độ** dưới câu hỏi để chọn giọng cùng ngôn ngữ buổi luyện; lựa chọn lưu trên trình duyệt, riêng cho tiếng Việt và tiếng Anh. Ứng dụng không dùng giọng tiếng Anh cho buổi tiếng Việt. Nếu máy không có giọng phù hợp, thử Microsoft Edge hoặc cài giọng đọc đúng ngôn ngữ trong Windows.

Âm thanh của mỗi câu hỏi được giữ trong bộ nhớ máy chủ 2 giờ, nên đọc lại cùng câu không tạo lại. Nội dung đọc bỏ khối code; với giọng trình duyệt, ứng dụng còn bỏ ký hiệu Markdown và chuẩn hóa một số thuật ngữ. Câu hỏi hiển thị trên màn hình vẫn giữ nguyên.

### Chạy VieNeu-TTS

Cần [Git](https://git-scm.com/) và [uv](https://docs.astral.sh/uv/). Trong thư mục có `AiInterview.sln`, mở một cửa sổ PowerShell riêng và chạy:

```powershell
.\scripts\Start-VieNeu.ps1
```

- Lần đầu, script tải VieNeu-TTS vào `%LOCALAPPDATA%\VieNeu-TTS` và cài thư viện bằng `uv sync`. Muốn cài chỗ khác thì thêm `-Path D:\VieNeu-TTS`.
- Server chạy ở `http://127.0.0.1:8000`, chế độ ONNX fp32. Lần chạy đầu tải model từ Hugging Face, cỡ vài trăm MB. Giữ cửa sổ mở trong lúc dùng web; nhấn Ctrl+C để dừng.
- **Chỉ dùng fp32.** Chế độ int8 chỉ đọc đúng trên CPU có VNNI (Intel Alder Lake trở lên, AMD Zen 4 trở lên); CPU khác chạy int8 sẽ đọc ra tiếng lảm nhảm.
- CPU chạy fp32 chỉ đọc một câu tại một thời điểm. Khi đang bận, VieNeu giữ câu sau trong hàng đợi; ứng dụng chờ tối đa `StartTimeoutSeconds` giây (mặc định 5) rồi mới chuyển sang Gemini TTS hoặc giọng trình duyệt.

Môi trường Development đã đặt sẵn `Speech:VieNeu:BaseUrl = http://127.0.0.1:8000`: có VieNeu thì dùng, không có thì tự lùi về nguồn kế tiếp. Không kết nối được VieNeu thì ứng dụng ngừng gọi VieNeu trong `CooldownSeconds` giây để nút đọc không bị chậm thêm.

### Cấu hình

| Cấu hình | Mặc định | Ý nghĩa |
|---|---|---|
| `Speech:VieNeu:BaseUrl` | rỗng (Development: `http://127.0.0.1:8000`) | Địa chỉ server VieNeu. Rỗng thì không dùng VieNeu |
| `Speech:VieNeu:VoiceVietnamese` | `Hải Đăng` | Giọng cho buổi tiếng Việt |
| `Speech:VieNeu:VoiceEnglish` | `Hải Đăng` | Giọng cho buổi tiếng Anh |
| `Speech:VieNeu:StartTimeoutSeconds` | `5` | Thời gian tối đa chờ VieNeu bắt đầu trả âm thanh, 1 đến 60 |
| `Speech:VieNeu:TimeoutSeconds` | `90` | Thời gian tối đa của một lần đọc, 10 đến 300 |
| `Speech:VieNeu:CooldownSeconds` | `30` | Thời gian ngừng gọi VieNeu sau lỗi kết nối, 0 đến 3600 |

Tên giọng phải viết đúng như danh sách của server, có dấu. Xem danh sách bằng `Invoke-RestMethod http://127.0.0.1:8000/v1/voices` khi server đang chạy; giọng sai tên thì VieNeu báo lỗi và ứng dụng chuyển sang nguồn kế tiếp. Trên máy chủ, đặt bằng biến môi trường, ví dụ `Speech__VieNeu__BaseUrl=http://127.0.0.1:8000`. Chỉ trỏ tới VieNeu chạy trên chính máy chủ hoặc trong mạng nội bộ tin cậy, vì câu hỏi được gửi tới địa chỉ này.

## Mở trình duyệt khi chạy Visual Studio

`src/AiInterview.Web/Properties/launchSettings.json` đã đặt `launchBrowser: true`. Chọn `AiInterview.Web` làm startup project, chọn profile **AiInterview**, nhấn F5 hoặc Ctrl+F5 để Visual Studio mở ứng dụng tại `http://localhost:5088`.

Với `Run.ps1`/`dotnet run`, có thể vẫn cần mở địa chỉ đó bằng tay. Chỉ chạy một phiên trên cổng 5088.
