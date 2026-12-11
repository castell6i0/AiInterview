# AI trong InterviewLab: người dùng không nhập key

> **Cập nhật 04/12/2026:** trang **Cài đặt AI** (`/AiSettings`) đã bỏ ở mọi vai. Sinh viên, giảng viên và quản trị viên đều không nhập API key trên web. Ứng dụng dùng một kết nối AI chung do người vận hành đặt trong cấu hình máy chủ. Hướng dẫn nhập key cá nhân ở các bản trước không còn đúng.

## Với người dùng

1. Đăng ký hoặc đăng nhập.
2. Xác nhận email. Tài khoản chưa xác nhận email xem được lịch sử và báo cáo nhưng chưa tạo được câu hỏi hay chấm điểm. Trang **Tổng quan** hiện nút **Xác nhận email** để gửi lại thư.
3. Lần đầu dùng AI, trang **Đồng ý gửi dữ liệu cho AI** (`/AiConsent`) giải thích dữ liệu nào được gửi tới nhà cung cấp AI đang dùng (Gemini hoặc OpenAI). Bấm **Đồng ý gửi dữ liệu cho {tên nhà cung cấp}** một lần. Ứng dụng quay lại đúng trang bạn đang làm, nội dung đã nhập vẫn còn.
4. Sau đó tạo buổi luyện, phỏng vấn theo CV, phân tích CV/JD và luyện điểm yếu không hỏi lại.

Nếu người vận hành đổi nhà cung cấp AI, ứng dụng hỏi đồng ý lại một lần cho nhà cung cấp mới. Chưa có chức năng rút lại đồng ý trên web.

Khi trang báo **AI chưa sẵn sàng**, máy chủ chưa có key dùng được hoặc quản trị đã tắt AI. Hãy liên hệ quản trị viên. Lịch sử, báo cáo, tiến bộ và trang lớp vẫn xem được.

## Với người vận hành: đặt key ở đâu

Key là cấu hình bí mật phía máy chủ, không nằm trong source, HTML, JavaScript hay database. Chỉ người vận hành đặt và thay key. Không ghi giá trị key thật vào tài liệu, file ZIP, ảnh chụp màn hình hay tin nhắn.

| Môi trường | Cách đặt |
|---|---|
| Máy phát triển (Development) | Chạy `.\Configure.ps1` tại thư mục có `AiInterview.sln`, chọn nhà cung cấp rồi nhập key (nhập ẩn). Câu hỏi "Chuỗi AI dự phòng" cho nhập thứ tự, ví dụ `Gemini,Groq,OpenAI`, rồi hỏi key (và địa chỉ, model với nhà cung cấp kiểu OpenAI) của từng tên. Enter giữ giá trị cũ, `-` tắt chuỗi. Script lưu vào .NET user-secrets ngoài source |
| Máy chủ (Production) | Biến môi trường hoặc kho bí mật của hosting: `AI__Provider`, `Gemini__ApiKey` hoặc `OpenAI__ApiKey`, `Gemini__Model` hoặc `OpenAI__Model`. Chuỗi dự phòng: `AI__Providers__0=Gemini`, `AI__Providers__1=Groq`, `OpenAiCompatible__Endpoints__0__Name=Groq`, `OpenAiCompatible__Endpoints__0__BaseUrl=https://api.groq.com/openai/v1`, `OpenAiCompatible__Endpoints__0__Model=openai/gpt-oss-120b`, `OpenAiCompatible__Endpoints__0__ApiKey=...` |

| Cấu hình | Ý nghĩa |
|---|---|
| `AI:Provider` | `Gemini` (mặc định) hoặc `OpenAI`. Bị bỏ qua khi `AI:Providers` có giá trị |
| `AI:Providers` | Chuỗi AI dự phòng theo thứ tự, ví dụ `["Gemini", "Groq", "OpenAI"]`. Mỗi tên là `Gemini`, `OpenAI` hoặc `Name` của một mục trong `OpenAiCompatible:Endpoints`. Chỉ tên đã có key mới được dùng. Rỗng (mặc định) thì chỉ dùng `AI:Provider` như trước |
| `AI:FirstTextTimeoutSeconds` | Mặc định 12. Khi tạo câu hỏi trong chuỗi, nhà cung cấp chưa trả chữ nào sau số giây này thì chuyển sang nhà cung cấp kế tiếp. Ngoại lệ: khi endpoint kiểu OpenAI phải dùng chế độ JSON không stream, đồng hồ này không áp dụng, giới hạn là `TimeoutSeconds` của endpoint |
| `OpenAiCompatible:Endpoints` | Danh sách nhà cung cấp kiểu OpenAI (Groq, Cerebras, OpenRouter): `Name` (chữ, số, gạch ngang, tối đa 20 ký tự, khác `Gemini` và `OpenAI`), `BaseUrl` (https), `ApiKey`, `Model` (tối đa 99 ký tự), `TimeoutSeconds` (mặc định 90), `MaxRequestsPerMinute` (mặc định 20) |
| `Gemini:QuestionThinkingLevel` | Mức suy nghĩ khi tạo câu hỏi: rỗng (mặc định), `minimal`, `low`, `medium`, `high`, `xhigh` (không phân biệt hoa thường, gửi đi dạng chữ thường; model nào nhận mức nào xem tài liệu Gemini). Rỗng thì không gửi, model dùng mức mặc định của nó (`gemini-3.1-flash-lite` mặc định là `minimal`). Dùng Gemini 3 Flash có thể đặt `minimal` để nhanh hơn. Gemini 2.5 phải để rỗng. Chấm điểm và phân tích CV không dùng giá trị này |
| `Gemini:ApiKey`, `OpenAI:ApiKey` | Key dùng chung của đơn vị vận hành |
| `Gemini:Model`, `OpenAI:Model` | Model tài khoản API dùng được |
| `AiQuota:SystemKeyEnabled` | `false` để tắt mọi thao tác AI, trang hiện "AI chưa sẵn sàng" |
| `AiQuota:RequireConfirmedEmail` | Mặc định `true`: tài khoản tự đăng ký khi SMTP đang bật phải xác nhận email mới dùng AI |
| `AiQuota:SystemRequestsPerDay`, `AiQuota:SystemRequestsPerMonth` | Hạn mức mỗi tài khoản, mặc định 100/ngày và 2000/tháng theo UTC, tính cả lần thử lại |

Khởi động lại ứng dụng sau khi đổi cấu hình. Kiểm tra bằng một buổi ngắn với dữ liệu mẫu trước khi cho sinh viên dùng. Trang quản trị **Sử dụng AI theo ngày** (`/AiUsage`) thống kê số lần gọi, không lưu nội dung phỏng vấn.

## Email xác nhận và SMTP

Vì AI chỉ mở cho tài khoản đã xác nhận email, website công khai cần bật SMTP để thư xác nhận gửi được: `Email:Enabled=true` cùng máy chủ, cổng, tài khoản gửi và `Email:PublicBaseUrl`. Xem [hướng dẫn email](EMAIL.vi.md). Khi chưa có SMTP, người dùng vẫn đăng ký và đăng nhập được nhưng không dùng được AI.

Tài khoản do seed hoặc Admin tạo dùng AI được ngay, không cần xác nhận email. Tài khoản tự đăng ký khi SMTP đang bật phải xác nhận email. Khi SMTP tắt, tài khoản tự đăng ký không bị bắt xác nhận, nên website công khai phải bật SMTP.

## Dữ liệu cũ

Bảng `UserAiSettings` của bản trước vẫn còn trong database nhưng ứng dụng không đọc nữa; key cá nhân đã lưu trước đây không được dùng và không được xóa tự động. Lịch sử, báo cáo và buổi đang dở được giữ nguyên. Buổi đang dở tiếp tục bằng kết nối chung sau khi người dùng đồng ý.

Migration `20261204030242_AddWeakPracticeCvAndClassBank` thêm cột đồng ý AI vào tài khoản (`AiConsentProvider`, `AiConsentAt`), bảng luyện điểm yếu và cột cho phỏng vấn theo CV. Áp dụng bằng `.\Run.ps1 -MigrateOnly` trước khi chạy bản mới. Xem [ERD](ERD.md).

Vẫn sao lưu ASP.NET Core Data Protection key ring cùng database: khóa này bảo vệ cookie đăng nhập và mã xác nhận email. Không đưa key ring, thư mục UserSecrets hay bản sao lưu database vào ZIP source.
