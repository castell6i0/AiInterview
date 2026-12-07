# Báo cáo kiểm thử: nâng cấp InterviewLab theo yêu cầu của thầy

Ngày 04/12/2026. Phạm vi gồm nhóm A, B, D, E, F và C4, C16, C17. Nhóm C còn lại không nghiệm thu vì chủ dự án đã bỏ ngân hàng câu hỏi theo lớp.

## Lần 1: TRẢ VỀ

Tester độc lập (không nhận lời giải thích của Dev).

### Lệnh và kết quả

| Lệnh | Kết quả |
|---|---|
| `dotnet build AiInterview.sln -c Release` | 0 cảnh báo, 0 lỗi |
| `AIINTERVIEW_TEST_SQL=1 dotnet test AiInterview.sln -c Release` | 413/413 đạt, 0 bỏ qua |
| `node --test tests/browser/*.test.cjs` | 57/57 đạt |
| `dotnet ef migrations has-pending-model-changes` | Không có thay đổi |
| `scripts/Check-RawSql.ps1` | Không đạt, xem L3 |

Chạy app thật trên DB thử `AiInterview_Test_QC_App`, kiểm migration trên `AiInterview_Test_QC_Mig`. Key giả, email tắt, không gọi AI thật. Hai DB đã xóa sau khi kiểm.

### Lỗi

| Mã | Mức | Nguồn | Mô tả |
|---|---|---|---|
| L1 | Chặn | Nhánh này | Số liệu "Luyện điểm yếu" ở Report chỉ đếm câu yếu của buổi đó (`InterviewsController.cs` dòng 208). Trang giảng viên xem sinh viên đếm cho cả sinh viên (`LecturerService.cs` dòng 83). Sai TC-E9, TC-E10. |
| L2 | Nặng | Có từ trước | Admin mở `/AiUsage` bị lỗi 500 vì EF không dịch được `OrderByDescending` đặt sau `Select` (`AiUsageController.cs` dòng 25 đến 32). Sai TC-A18. |
| L3 | Nhẹ | Môi trường | `Check-RawSql.ps1` báo 2 file nhánh không sửa: `20261110030924_AddSecurityLimitsAndAiUsage.cs`, `LocalDbStartup.cs`. PM đã xác minh: hash trong allowlist khớp file ở checkout chính `D:\AiInterview`. Worktree khác hash chỉ vì Git đổi xuống dòng khi checkout (`core.autocrlf=true`). Theo quyết định của PM, không sửa script. |

### Góp ý xử lý trong vòng sửa 1

- Help và Privacy còn ghi sẽ gửi "đáp án gợi ý của lớp" cho AI.
- Điểm 4,99 bị làm tròn thành "5,0" ngay cạnh chữ "dưới 5 điểm".
- `ProgressService.Criteria` làm tròn kiểu ToEven, trong khi điểm tổng làm tròn AwayFromZero.

### Góp ý không sửa (PM quyết)

- Thông báo lỗi binding tiếng Anh có sẵn từ trước.
- Khi không có JS, lỗi 429 làm mất nội dung đang nhập. Có JS thì vẫn giữ.
- Điểm hiện theo vi-VN (4,99) vì cả ứng dụng đặt văn hóa vi-VN.
- Hạ migration không trả `NeedsPractice` về giá trị cũ.

### Bảng tiêu chí

| Tiêu chí | Kết quả | Bằng chứng |
|---|---|---|
| A1, A2 | Đạt | Menu 3 vai không còn Cài đặt AI. `/AiSettings`, `/AiSettings/Save`, `/Home/Setup`, `/Dashboard/PracticeWeak` trả 404 |
| A3 | Đạt | Dòng `UserAiSettings` cá nhân không được dùng, log ghi Gemini/System |
| A4 | Đạt | Hết quota ngày trả 409 `system_quota_daily`, nháp còn |
| A5 | Đạt một phần | Quota tháng và phút đạt. `system_concurrency` chỉ có test |
| A6, A7 | Đạt | Email chưa xác nhận: 409 kèm đường dẫn xác nhận. Xác nhận xong thì dùng được ngay |
| A8 | Đạt | Không có key: 7 trang hiện "AI chưa sẵn sàng", nút gửi tắt |
| A9, A11 đến A17 | Đạt | Đồng ý một lần, đổi nhà cung cấp thì hỏi lại, chặn `returnUrl` ra ngoài |
| A10 | Đạt một phần | Đổi trình duyệt chưa kiểm |
| A18 | Sai | L2 |
| B1 đến B6 | Chưa kiểm live | Cần AI chấm thật. Cùng quy tắc đã kiểm qua phần nạp dữ liệu của migration (F2) |
| B7 đến B12 | Đạt | Tick, bỏ tick, giữ câu có lần luyện hoặc nháp, 404 với lượt của người khác |
| B13 | Đạt | Hai nhóm, phân trang 20 câu, tham số trang lạ không lỗi, trang trống có liên kết |
| B14, B16, B20, B21, B24 đến B26 | Đạt | Giới hạn 20.000 ký tự, giữ nháp khi lỗi, phân quyền |
| B15, B17 đến B19, B22 | Chưa kiểm live | Cần AI trả điểm, có test của Dev |
| B23 | Đạt một phần | Ô code giữ thụt lề. Phần review chưa chạy với AI |
| C4, C16 | Đạt | Câu lớp không lộ ra trang Admin, seed không đụng câu lớp |
| C17 | Chưa kiểm live | Cần AI sinh câu hỏi |
| D1 đến D4, D6, D7, D16, D19, D20 | Đạt | Kiểm live, 0 lần gọi AI |
| D5, D17, D18 | Đạt một phần | Phần cần AI phân tích CV và phần nộp bài sau khi hoàn thành chưa kiểm |
| D8 đến D15 | Chưa kiểm live | Cần AI sinh câu hỏi |
| E1 đến E4, E7, E8, E11 | Đạt | 5,20 → 6,75, +1,55. Phân quyền 404/404/Login |
| E9, E10 | Sai | L1 |
| E5, E6, E12, E13 | Chưa kiểm live | Có test của Dev |
| F1 đến F3, F5, F7 đến F9, F11 đến F13 | Đạt | Nâng, nâng lại, hạ migration giữ dữ liệu cũ. Ràng buộc DB chặn dữ liệu sai |
| F4, F14 | Chưa kiểm live | Cần AI |
| F10 | Sai | L3, lỗi môi trường |
| Giao diện 360/768/1280, sáng/tối | Chưa kiểm | Tester không đăng nhập trong trình duyệt nhúng |

### An toàn

Tester không sửa file (`git status` khớp ảnh chụp 117 dòng trước lượt). Không đọc secret, không gọi AI thật (8 dòng log `network` do proxy chết chặn), không gửi email. DB thử đã xóa.

## Vòng sửa 1 (Dev)

| Mục | File |
|---|---|
| L1: báo cáo và trang giảng viên cùng đếm câu yếu cho cả sinh viên | `ProgressService.cs`, `InterviewsController.cs`, `LecturerService.cs`, test `ReportAndLecturerPageShowTheSameStudentWideWeakStatsAcrossSessions` |
| L2: `/AiUsage` sắp xếp và phân trang trên nhóm trước khi `Select` | `AiUsageController.cs`, test `AdminUsagePageGroupsTheSelectedDayAndOrdersByRequests` |
| Bỏ "đáp án gợi ý của lớp" | `Home/Help.cshtml`, `Home/Privacy.cshtml` |
| Điểm từng câu 2 số lẻ | `Interviews/Report.cshtml`, `Interviews/Replay.cshtml` |
| Làm tròn tiêu chí AwayFromZero | `ProgressService.cs`, thêm ca test |
| Tài liệu theo cách đếm mới | `README.md`, `docs/USER-GUIDE.vi.md` |

PM chạy lại: build 0 lỗi, 415/415 test .NET gồm SQL, 57/57 test JS.

## Lần 2: ĐẠT

Cùng Tester, chạy thật trên DB thử `AiInterview_Test_QC2_App`, chỉ dùng log AI giả.

| Mục | Kết quả | Bằng chứng |
|---|---|---|
| L1, TC-E9, TC-E10 | Đạt | SV có 4 câu yếu ở 3 buổi. Báo cáo cả 5 buổi (SV và GV xem) và trang GV đều ra "3 / 4 câu · 1 · 3 lần". SV khác không lẫn số |
| Luyện lại chỉ đổi khối câu yếu | Đạt | Thêm lần luyện 7,5 thì cả hai nơi đổi thành "2 / 4 · 2 · 4". Checksum Evaluations, TurnEvaluations, TurnScores không đổi |
| E11, E12, lớp đã đóng | Đạt | GV lớp khác, SV khác, Admin 404. SV rời lớp: GV mở được báo cáo đã nộp nhưng không có tab Tiến bộ và khối câu yếu |
| L2, TC-A18 | Đạt | 209 log giả, 63 nhóm. Trang 1 có 50 dòng, trang 2 có 13. Thứ tự, token, chi phí khớp số tự tính. SV và GV bị chặn |
| Help, Privacy | Đạt | Không còn "đáp án gợi ý" ở view và tài liệu |
| Điểm 4,99 | Đạt | Report "4,99 /10", Replay "Điểm 4,99/10" |
| Làm tròn ca .xx5 | Đạt | 6,125 ra 6,13, 6,425 ra 6,43, radar báo cáo và radar tiến bộ trùng số |
| E1 đến E4 | Đạt | +1,55 tăng, −1,75 giảm, buổi đầu, báo cáo tạm thời không so |
| B7 đến B12 | Đạt | Tick, bỏ tick, giữ câu có lần luyện hoặc nháp, 404 với dữ liệu người khác |
| Build, test | Đạt | 415/415 .NET gồm SQL, 57/57 JS, không thay đổi model |

Góp ý không chặn, giữ nguyên: điểm tiêu chí trong thẻ câu dùng `0.#`; điểm tổng buổi dùng `0.0`; `/AiUsage?day=abc` hiện hôm nay thay vì báo lỗi. Cả ba có từ trước.

Tester không sửa file (trạng thái và diff worktree khớp ảnh chụp trước lượt). DB thử đã xóa.

## PM xem giao diện thật

App chạy trên DB thử `AiInterview_Test_PM_UI` (đã xóa), key giả, chặn mạng ra ngoài bằng proxy chết, tài khoản sinh viên mẫu của DB thử.

| Trang | 1280 tối | 768 sáng | 360 tối và sáng |
|---|---|---|---|
| `/Practice` | Đúng thiết kế, vạch mốc 7, hai nhóm | Không tràn | Không tràn, nút đủ to |
| `/Practice/Question/{id}` | Có khung Tiến trình câu này | Không tràn, câu code có dòng "Code được AI review, không chạy." | Không tràn |
| `/Interviews/Cv` | Đúng | Không tràn | Không tràn |
| `/Interviews/Create`, `/Dashboard`, `/AiConsent`, `/Home/Help` | | Không tràn | Không tràn |

Lỗi PM tự sửa: trang `/Interviews/Cv` lặp dòng "PDF hoặc DOCX, tối đa 5 MB…" hai lần khi chưa có CV. Đã bỏ dòng 38 của `Views/Interviews/Cv.cshtml`, giữ dòng gắn `aria-describedby`. Chạy lại: build 0 lỗi, 415/415 .NET, 57/57 JS.

Chưa xem bằng mắt: tab Tiến bộ ở báo cáo và trang giảng viên (cần buổi đã chấm). Hai trang này có kiểm HTML của Tester và ảnh chụp của Dev ở 1280 tối và 360 sáng.

## QA soát lần cuối: ĐẠT CÓ ĐIỀU KIỆN

QA truy vết mọi TC trong phạm vi tới code và test, chạy lại build, 415/415 test .NET gồm SQL, 57/57 test JS, `Test-SourceSecrets.ps1` đạt (328 file). Không có lỗi chặn hay nặng. QA không sửa file.

| Mã | Mức | Xử lý |
|---|---|---|
| N1 | Nhẹ | TC-F10 chỉ chứng minh được ở checkout chính. Điều kiện: chạy lại `Check-RawSql.ps1` ở `D:\AiInterview` sau khi gộp nhánh |
| N2 | Nhẹ | POST `/AiConsent` chưa có policy riêng và giới hạn body riêng. Trả Dev |
| N3 | Nhẹ | Cột `Sessions.UsesCvItems` chưa có trong kế hoạch. PM đã ghi vào `ke-hoach.md` |
| N4 | Nhẹ | PM tự sửa `Views/Interviews/Cv.cshtml` sau lần 2. Dev smoke lại trang này |
| N5 | Nhẹ | Trạng thái và danh sách TC chưa kiểm live chưa ghi. PM đã ghi vào `ke-hoach.md` |
| N6 | Nhẹ | `AiConsentService.Provider` không còn dùng. Trả Dev |
| N7 | Nhẹ | `docs/CLIENT-RATE-LIMIT.vi.md:32` còn nhắc Cài đặt AI. Trả Dev |

Vòng sửa sau QA: Dev đã sửa N2 (policy `ai-consent` 5 lượt/60 giây, body 8192 byte, smoke 413 và 429), N6, N7. PM chạy lại: build 0 lỗi, 417/417 test .NET gồm SQL, 57/57 test JS, `Test-SourceSecrets.ps1` đạt.

## Sửa sau review của PM (05/12/2026)

PM review lại theo 3 câu hỏi của chủ dự án và thấy 4 lỗ hổng. Chủ dự án duyệt sửa cả 4. PM tự sửa, chưa qua Tester/QA mới.

| # | Lỗ hổng | Cách sửa | Test |
|---|---|---|---|
| 1 | Tài khoản seed hoặc Admin tạo không dùng được AI khi chưa có SMTP | Chỉ bắt xác nhận khi `EmailConfirmationRequired = 1` (tự đăng ký lúc SMTP bật), ở `AiRequestLimiter` và `AiConsentService` | `AiConsentTests`, `AiQuotaSecurityTests` |
| 2 | Chỉ luyện lại từng câu, không luyện được cả chủ đề yếu | Buổi có `FocusSkills` thì mọi câu chính phải hỏi vào các chủ đề đó. Nút "Luyện các chủ đề này" lúc đầu mở `/Interviews/Create?focusSkills=…`; đã đổi lần 2 bên dưới | `SqlIntegrationTests` (chỉ dẫn gửi AI) |
| 3 | Chép "Gợi ý trả lời tốt hơn" là đủ 7 điểm, câu thành "Đã vững" | Đạt 7 ở câu gốc thì AI ra câu tương tự (`practice-variant`); phải đạt 7 ở câu đó mới "Đã vững", dưới 7 quay về câu gốc. Tạo câu lỗi thì không lưu lần chấm, bài còn trong nháp. Khóa chống nộp trùng và thời gian chờ của trình duyệt tính đủ 2 lần gọi AI. Migration `AddPracticeVariant` | `WeakPracticeTests`, `ProgressTests` |
| 4 | Buổi CV vẫn có câu "Use CV only as relevant scenario context" nên dễ hỏi vòng vo | Câu đó chỉ còn ở buổi thường. Buổi CV: mục CV ưu tiên hơn target, phải hỏi vai trò, quyết định, vấn đề hoặc kết quả của chính sinh viên. `cvKeyword` phải có trong CV gốc khi mục CV có chung từ với CV. Prompt phân tích CV giữ nguyên tên dự án, công ty, công nghệ | `QuestionPlanningTests`, `CvInterviewSqlTests` |

PM chạy: build 0 lỗi, 424/424 test .NET gồm SQL, 57/57 test JS, `has-pending-model-changes` không còn thay đổi, `Check-RawSql.ps1` chỉ báo 2 file cũ như trước (migration mới không có raw SQL), `Test-SourceSecrets.ps1` đạt (330 file). Chưa chạy với AI thật, chưa xem bằng mắt trang luyện câu tương tự.

## Đổi theo yêu cầu chủ dự án (05/12/2026, lần 2)

| # | Yêu cầu | Cách làm | Test |
|---|---|---|---|
| 5 | Trang Phỏng vấn theo CV không bắt chọn vị trí | Bỏ ô vị trí. Buổi CV không thuộc bài tập dùng vị trí ẩn "Theo CV" (`IsActive = 0`, server tự tạo một lần, có xử lý tạo đồng thời), prompt bảo AI tự suy vai trò từ CV. Bài tập của lớp vẫn kiểm và giữ vị trí giảng viên giao. Không có migration | `CvInterviewSqlTests` |
| 6 | Bấm "Luyện các chủ đề này" thì vào luyện luôn, không tạo buổi | Nút và tên từng chủ đề ở Tổng quan mở `/Practice/Topics?topics=…`: chuyển thẳng tới câu yếu điểm thấp nhất có chủ đề đó (Đang luyện trước, rồi Đã vững), không gọi AI. "Luyện câu tiếp theo" giữ trong các chủ đề đó. Không có câu nào thì về trang Luyện điểm yếu kèm thông báo và lối tạo buổi tập trung | `WeakPracticeTests` |

PM chạy: build 0 lỗi, 425/425 test .NET gồm SQL, 57/57 test JS, `Test-SourceSecrets.ps1` đạt (330 file). Chưa xem bằng mắt sau khi đổi.

## Đổi theo yêu cầu chủ dự án (07/12/2026, lần 3)

Chủ dự án chốt: thêm bảng buổi luyện; làm lần lượt từng câu; buổi luyện gồm mọi câu yếu của buổi gốc; đổi mọi chỗ so sánh sang "buổi gốc → buổi luyện".

| # | Yêu cầu | Cách làm | Test |
|---|---|---|---|
| 7 | `/Practice` có 2 chế độ: luyện từng câu và luyện theo buổi | Tab "Luyện từng câu" giữ như cũ. Tab "Luyện theo buổi" (`?mode=session`) gom câu yếu theo buổi gốc, phân trang 20 buổi. "Luyện cả buổi này" (POST `/Practice/Round`, chống giả mạo, giới hạn `practice`, body 8 KB) tạo `PracticeRounds` hoặc tiếp tục buổi luyện mới nhất còn câu chưa làm, rồi mở câu đầu chưa làm. Trang câu có `?round=`: hiện "Câu x/y", "câu tiếp theo" chỉ đi qua câu chưa làm của buổi luyện, hết câu thì "Xem kết quả buổi luyện". AI chấm từng câu, giữ luật câu tương tự. Câu không thuộc buổi luyện, buổi luyện của người khác: 404, không gọi AI. Migration `AddPracticeRound` (bảng mới, cột nullable, không raw SQL) | `ProgressTests`, `WeakPracticeTests`, `RequestProtectionTests` |
| 8 | Tiến bộ so buổi gốc với buổi luyện của nó, trên đúng câu đã luyện | `ProgressService.CompareAsync(session, round)`: mỗi câu lấy `FirstScore` → lần nộp câu gốc mới nhất trong buổi luyện; trung bình và chênh lệch chỉ tính câu đã luyện câu gốc. Câu tương tự hiện dòng riêng "Câu tương tự do AI ra", "không tính". Luyện lẻ ngoài buổi luyện không đổi phần này. Áp cho tab Tiến bộ, trang `/Interviews/Compare/{id}?round=` (câu trả lời cạnh nhau, chọn buổi luyện), trang sinh viên của giảng viên (buổi luyện gần nhất). Bỏ so hai buổi khác câu hỏi: form "So sánh hai buổi" ở Lịch sử, chênh lệch theo buổi trước ở trang giảng viên, `ProgressService.Previous` | `ProgressTests` |

PM chạy: build 0 lỗi, 425/425 test .NET gồm SQL, 57/57 test JS, `has-pending-model-changes` không còn thay đổi, `Test-SourceSecrets.ps1` đạt (332 file). Xem bằng mắt trên web thử (DB `AiInterview_Test_Ui`, nền tối, rộng 800): tab Luyện theo buổi, tạo buổi luyện, trang câu "Câu 1/3", tab Tiến bộ, trang so sánh có câu tương tự. Chưa chạy với AI thật, chưa xem trang giảng viên, nền sáng và mobile.
