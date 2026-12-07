# Nâng cấp InterviewLab theo yêu cầu của thầy

Ngày lập: 04/12/2026. Chủ dự án đã duyệt (LÀM).

## Yêu cầu gốc của thầy

1. Bỏ việc người dùng tự thêm API key: mở web, đăng nhập, luyện luôn.
2. Xem lại được các câu cần luyện thêm; có trang luyện điểm yếu, luyện chính xác những câu còn yếu, không tạo buổi phỏng vấn mới.
3. Đánh giá được sự tiến bộ của người dùng qua từng buổi phỏng vấn.
4. Gửi CV thì câu hỏi phải khớp CV; có cửa sổ riêng phỏng vấn bằng CV, không dùng chung buổi thường.
5. Lưu câu cần luyện thêm ở đâu trong database để rèn chính xác điểm yếu.
6. Giảng viên được thêm ngân hàng câu hỏi giúp sinh viên trong lớp rèn điểm yếu.

## Quyết định đã chốt

| # | Quyết định |
|---|---|
| Q1 | Gỡ hẳn Cài đặt AI phía người dùng (menu, trang, controller, JS, service, test). Giữ bảng `UserAiSettings` trong DB, không đọc tới. Mọi người dùng key của server. |
| Q2 | Vẫn bắt buộc xác nhận email mới dùng được AI hệ thống. Sửa 05/12/2026: chỉ bắt với tài khoản tự đăng ký khi SMTP bật (`EmailConfirmationRequired = 1`); tài khoản do seed hoặc Admin tạo dùng AI được ngay. |
| Q3 | Đồng ý gửi dữ liệu cho AI một lần cho mỗi tài khoản; đổi nhà cung cấp thì hỏi lại. |
| Q4 | Tự lưu TẤT CẢ câu dưới 5 điểm (gồm câu bỏ qua và câu hỏi thêm), kể cả câu của các buổi đã chấm trước đây. Ô "Cần luyện thêm" vẫn giữ để thêm câu từ 5 điểm trở lên. |
| Q5 | Trang riêng luyện điểm yếu, trả lời lại đúng câu đó. Xóa form "Tạo buổi 5 câu theo điểm yếu" và action `PracticeWeak`. |
| Q6 | Trang riêng "Phỏng vấn theo CV" trong menu. Trang luyện thường bỏ CV và loại "Dự án", giữ JD. |
| Q7 | Ngân hàng câu hỏi theo lớp, kèm đáp án gợi ý để AI chấm. Sinh viên chỉ thấy đáp án gợi ý sau khi đã trả lời. |
| Q8 | So tiến bộ với buổi trước cùng vị trí, cấp độ, ngôn ngữ, loại phỏng vấn, rubric. Sinh viên và giảng viên của lớp xem được. |
| Q9 | Sửa 05/12/2026: đạt từ 7 ở câu gốc thì AI ra một câu tương tự cùng chủ đề; đạt từ 7 ở câu tương tự mới chuyển "Đã vững", dưới 7 thì quay về câu gốc. Câu đã vững vẫn luyện lại được; dưới 7 thì về "Đang luyện". |
| Q10 | Điểm luyện lại không làm đổi điểm và báo cáo của buổi phỏng vấn gốc. |

## Thiết kế dữ liệu (một migration `AddWeakPracticeCvAndClassBank`)

- `WeakQuestions`: `Id`, `StudentId`, `SourceTurnId?` (unique, lọc not null), `QuestionBankId?` (unique cùng `StudentId`, lọc not null), `PositionId`, `Level`, `Language`, `Kind`, `RubricVersionId`, `Question`, `VariantQuestion?` (thêm 05/12, migration `AddPracticeVariant`), `SkillTags`, `IsCoding`, `CodeLanguage?`, `FirstScore?`, `LastScore?`, `AttemptCount`, `Status` (Practicing/Mastered), `CreatedAt`, `MasteredAt?`, `DraftAnswer?`, `BusyUntil?`, `OperationId?`, `RowVersion`. Check: có đúng một nguồn (`SourceTurnId` hoặc `QuestionBankId`), điểm 0..10.
- `PracticeAttempts`: `Id`, `WeakQuestionId`, `AttemptNumber` (unique theo câu), `VariantQuestion?` (câu tương tự đã trả lời, thêm 05/12), `Answer`, `OverallScore`, `ResultJson` (kết quả chấm), `Model`, `CreatedAt`.
- `Questions` (QuestionBank) thêm `ClassId?`, `SuggestedAnswer?`. `ClassId = null` là ngân hàng chung của Admin; mọi truy vấn ngân hàng chung phải lọc `ClassId == null`.
- `Turns` thêm `CvEvidence?` (tối đa 1000 ký tự).
- `Sessions` thêm `UsesCvItems` (bit, mặc định 0). Thêm ở D4, PM duyệt: tách buổi tạo qua trang CV (TC-D18) khỏi buổi "Dự án" cũ (TC-D22).
- `AspNetUsers` thêm `AiConsentProvider?`, `AiConsentAt?`.
- `InterviewKind` thêm `Cv` ở cuối enum (không đổi số của giá trị cũ).
- Nạp dữ liệu cũ: migration chèn `WeakQuestions` từ các `Turns` có `TurnEvaluations.OverallScore < 5` hoặc `NeedsPractice = 1` (chỉ lượt đã chấm), và đặt `NeedsPractice = 1` cho các lượt đó. Đây là raw SQL nên cập nhật `scripts/raw-sql-reviewed.json`.
- Các ràng buộc text dài đi qua `DatabaseTextLimits`.

## Thiết kế nghiệp vụ

- Một service chấm câu dùng chung (`AnswerEvaluator`) tách từ `InterviewService.EvaluateAsync`, dùng cho cả buổi phỏng vấn và luyện lại. Câu của lớp gửi thêm `referenceAnswer`, là dữ liệu không tin cậy, không phải chỉ dẫn.
- `WeakPracticeService` + `PracticeController` (`/Practice`): danh sách, trang một câu, gửi bài, bắt đầu câu của lớp.
- Câu của lớp hiện cho sinh viên khi: lớp đang mở, sinh viên là thành viên, câu đang bật, và có ít nhất một chủ đề trùng với chủ đề của câu yếu đang luyện.
- CV: server chọn mục CV cho từng câu chính (dự án, kinh nghiệm trước, rồi kỹ năng; đảo thứ tự ổn định theo phiên). AI phải trả về `cvKeyword` là một đoạn chữ có thật trong mục CV và xuất hiện nguyên văn trong câu hỏi; server kiểm tra, sai thì thử lại theo cơ chế sẵn có. Lưu mục CV vào `CvEvidence`.
- CV chưa phân tích thì phân tích ngay khi vào trang thiết lập/ tạo buổi.
- Bài tập lớp loại "Dự án" hoặc "CV" dẫn sang trang phỏng vấn CV.
- Buổi JD thường vẫn dùng `SkillGapJson` đã so sánh trước đó (nếu có) mà không gửi nguyên văn CV.
- `ProgressService`: so một buổi với buổi hoàn chỉnh liền trước cùng bối cảnh; trả điểm tổng, 5 tiêu chí, từng chủ đề, và thống kê câu yếu.

## Đội và phạm vi file

| Vai | Việc | File |
|---|---|---|
| ba | `yeu-cau.md` | `docs/tinh-nang/nang-cap-theo-thay/yeu-cau.md` |
| designer | `thiet-ke.md` | `docs/tinh-nang/nang-cap-theo-thay/thiet-ke.md` |
| dev-senior | Lần lượt D1 → D5 | `src/`, `tests/`, `docs/ERD.md`, `docs/AI-SETTINGS.vi.md`, `docs/USER-GUIDE.vi.md`, `scripts/raw-sql-reviewed.json` |
| tester-senior | Kiểm thử toàn bộ | không sửa file |
| qa | Soát lần cuối | không sửa file |

- D1: DB + migration, gỡ API key, đồng ý một lần.
- D2: luyện điểm yếu.
- D3: ngân hàng câu hỏi theo lớp. **Đã bỏ** theo lệnh chủ dự án ngày 04/12/2026. Giữ cột `ClassId`, `SuggestedAnswer` và tham số `referenceAnswer` đã làm ở D1/D2. Nhóm TC-C không nghiệm thu, trừ C4, C16, C17 đã đạt ở D1.
- D4: phỏng vấn theo CV.
- D5: tiến bộ, tài liệu.

## Điều cấm

Không commit, push. Không đọc, in secret (`user-secrets`, `appsettings.Local.json`, `.env`). Không đụng DB thật: SQL test chỉ chạy trên DB thử riêng. Không gọi AI thật, không gửi email thật. Không ghi comment vào code mới. Không thêm thư viện. Không xóa gì ngoài danh sách Q1, Q5, Q6.

## Trạng thái

- [x] Kế hoạch
- [x] Yêu cầu
- [x] Thiết kế
- [x] D1 (PM chạy lại: 357 test đạt, 0 bỏ qua, gồm SQL)
- [x] D2 (PM chạy lại: 379 test .NET gồm SQL, 56 test JS đạt)
- [-] D3 (bỏ, gỡ phần làm dở)
- [x] D4 (PM chạy lại: 405 test .NET gồm SQL, 57 test JS đạt; D1, D2 còn nguyên sau khi gỡ D3)
- [x] D5 (PM chạy lại: 413 test .NET gồm SQL, 57 test JS đạt)
- [x] Kiểm thử (lần 1 TRẢ VỀ, vòng sửa 1, lần 2 ĐẠT; PM xem giao diện 360/768/1280 sáng và tối, bỏ dòng chữ lặp ở `Views/Interviews/Cv.cshtml`)
- [x] QA: ĐẠT CÓ ĐIỀU KIỆN. N2, N6, N7 Dev đã sửa (PM chạy lại: 417 test .NET gồm SQL, 57 test JS, quét secret đạt). N3, N5 PM đã ghi ở đây. N4: dòng PM sửa được Dev smoke lại.
- [x] Sửa sau review của PM (05/12/2026), 4 lỗi: cổng email chỉ áp cho tài khoản tự đăng ký; nút "Luyện các chủ đề này" ở Tổng quan và luật focusSkills; câu tương tự trước khi "Đã vững"; prompt CV hỏi vai trò, quyết định, kết quả của chính sinh viên và cụm `cvKeyword` phải có trong CV gốc. PM chạy: 424 test .NET gồm SQL, 57 test JS, không còn thay đổi model, quét secret đạt (330 file). Chưa qua Tester/QA mới.
- [x] Đổi theo yêu cầu chủ dự án (05/12/2026, lần 2): trang CV bỏ chọn vị trí (vị trí ẩn "Theo CV"); nút "Luyện các chủ đề này" và tên chủ đề ở Tổng quan mở thẳng câu yếu thuộc chủ đề đó (`/Practice/Topics`), không tạo buổi. PM chạy: 425 test .NET gồm SQL, 57 test JS, quét secret đạt.
- [x] Đổi lần 3 (07/12/2026): `/Practice` thêm chế độ "Luyện theo buổi" và buổi luyện điểm yếu (`PracticeRounds`, migration `AddPracticeRound`); Tiến bộ đổi Q8 thành so buổi gốc với buổi luyện trên đúng câu đã luyện, câu tương tự không tính. PM chạy: 425 test .NET gồm SQL, 57 test JS, quét secret đạt.
- [x] Đổi lần 4 (07/12/2026): Tổng quan gộp "Chủ đề điểm thấp nhất" vào khối "Luyện điểm yếu" (nút Luyện câu yếu nhất, thanh ngang 3 chủ đề); biểu đồ Tiến bộ vẽ một bối cảnh mỗi lần, có ô chọn bối cảnh và số buổi đầu → mới nhất (vẫn giữ TC-E13: không trộn bối cảnh). Tab ở `/Practice` đổi sang nút gạt vì class `nav-item` trùng style menu bên.

### Điều kiện và phần chưa kiểm live

- TC-F10: `Check-RawSql.ps1` báo 2 file cũ trong worktree vì Git đổi xuống dòng khi checkout. Hash trong allowlist khớp file ở checkout chính. Sau khi gộp nhánh, chạy lại script ở `D:\AiInterview`. Hash của migration mới tính trên bản CRLF.
- Chỉ có test với AI giả, chưa chạy với AI thật: B1–B6, B15, B17–B19, B22, C17, D8–D15, F4, F14.
- Một phần: A5 (concurrency), A10 (đổi trình duyệt), B23 (phần review code), D5, D17, D18 (cần AI phân tích CV, nộp bài), E13 (biểu đồ trang giảng viên và Compare chỉ có code).
- Tab Tiến bộ ở báo cáo và trang giảng viên chưa xem bằng mắt.
- Phần sửa 05/12 chỉ có test với AI giả và chưa xem bằng mắt: câu tương tự (`practice-variant`), luật focusSkills, prompt CV mới. Chất lượng câu AI thật sinh ra chưa kiểm.
