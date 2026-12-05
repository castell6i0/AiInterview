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

Việc đổi nhà cung cấp không xóa lịch sử học tập. Ứng dụng không tự gửi nội dung sang nhà cung cấp khác khi gặp lỗi. Sau khi đổi, mỗi tài khoản được hỏi đồng ý một lần cho nhà cung cấp mới trước khi gửi dữ liệu, kể cả khi tiếp tục buổi đang dở.

Bản bàn giao không chứa cấu hình bí mật. Script cấu hình lưu vào .NET user-secrets ngoài source; biến môi trường ưu tiên cao hơn. Bảng `UserAiSettings` của bản cũ còn trong database nhưng không được dùng. Không chia sẻ file local cũ, thư mục UserSecrets, key ring hoặc backup database.

## Khi AI lỗi giữa buổi

Câu trả lời đã được xác nhận lưu và các lượt chấm thành công vẫn giữ trong database. Nếu hết tín dụng hoặc chạm giới hạn chi tiêu, kiểm tra mục thanh toán/hạn mức của nhà cung cấp và xử lý trước khi thử lại; thử liên tục không khôi phục hạn mức. Nếu gọi quá nhanh, dịch vụ đang bận hoặc mạng bị gián đoạn, chờ theo thông báo rồi dùng nút thử lại ngay trong buổi đang dở.

Web không còn nút kiểm tra kết nối. Khi người dùng báo lỗi AI, người vận hành kiểm tra key, model, hạn mức của tài khoản nhà cung cấp và trang **Sử dụng AI theo ngày** (`/AiUsage`), rồi thử một buổi ngắn.

OpenAI có thể trả HTTP 200 để bắt đầu luồng nhưng gửi lỗi trong luồng thay vì nội dung. Lỗi `credit_balance_exhausted` / `insufficient_quota` cần kiểm tra Billing/Limits trên OpenAI Platform; không xử lý như dịch vụ tạm ngừng. Xem [mã lỗi OpenAI](https://developers.openai.com/api/docs/guides/error-codes).

## Chọn giọng đọc tiếng Việt hoặc tiếng Anh

Trong phòng luyện, mở **Giọng đọc và tốc độ** dưới câu hỏi. Chỉ các giọng cùng ngôn ngữ buổi luyện được hiển thị. Chọn giọng nghe rõ nhất và tốc độ phù hợp; lựa chọn lưu trên trình duyệt, riêng cho tiếng Việt và tiếng Anh.

Ứng dụng đợi danh sách giọng tải xong trước khi đọc, không tự dùng giọng tiếng Anh cho buổi tiếng Việt khi thiếu giọng. Nếu không có giọng phù hợp, thử Microsoft Edge hoặc cài giọng đọc đúng ngôn ngữ trong Windows. Giọng đọc do trình duyệt và thiết bị cung cấp; đổi Gemini sang OpenAI **không tự đổi hệ thống giọng đọc thành OpenAI TTS**.

Câu hỏi chỉ được đọc sau khi nhận đầy đủ và được server kiểm tra. Nội dung đọc bỏ ký hiệu Markdown, không đọc nguyên khối code, chuẩn hóa một số thuật ngữ, và chia đoạn tại khoảng trắng để tránh cắt từ. Câu hỏi hiển thị trên màn hình vẫn giữ nguyên.

**13 kiểm thử TTS tự động** đã kiểm tra việc chọn giọng, thời điểm tải giọng, lưu lựa chọn, chia đoạn, hủy phát cũ và lỗi trình duyệt bằng đối tượng kiểm thử. Chưa có xác nhận nghe thực tế của người dùng cho bản sửa này. Hãy nghe thử cả tiếng Việt và tiếng Anh trên chính máy sử dụng để chọn giọng phù hợp.

## Mở trình duyệt khi chạy Visual Studio

`src/AiInterview.Web/Properties/launchSettings.json` đã đặt `launchBrowser: true`. Chọn `AiInterview.Web` làm startup project, chọn profile **AiInterview**, nhấn F5 hoặc Ctrl+F5 để Visual Studio mở ứng dụng tại `http://localhost:5088`.

Với `Run.ps1`/`dotnet run`, có thể vẫn cần mở địa chỉ đó bằng tay. Chỉ chạy một phiên trên cổng 5088.
