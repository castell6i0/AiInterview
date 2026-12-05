# Thiết kế: nâng cấp InterviewLab theo yêu cầu của thầy

Nguồn: `ke-hoach.md`, `yeu-cau.md`, `UI-REDESIGN-PROMPT.md` mục 1-4. View nằm ở `src/AiInterview.Web/Views`. Chữ trong ngoặc kép là chữ hiện trên màn hình, chép nguyên.

## 0. Quy ước chung

| Việc | Cách làm |
|---|---|
| Khung trang | `btn-back` (nếu là trang con) → `page-heading` → nội dung. `h1` đã ẩn và hiện ở thanh trên, nên thông tin cần thấy đặt ở `<p>` của `page-heading` |
| Nút | 5 biến thể sẵn có. Mỗi màn một `btn-primary` đang bấm được; nút lặp theo dòng luôn `btn-secondary` |
| Điểm ở vòng luyện và tiến bộ | `0.00`, class `score-value score-{band}`, kèm nhãn `Ui.Score().Label`. Trang cũ giữ `0.0` (TC-B24) |
| Chênh lệch | Helper mới `Ui.Delta(now, before)` trả (Text, Tone, Word): "+1.55 tăng" `text-success`, "−0.40 giảm" `text-danger`, "0.00 giữ nguyên" `text-muted`. Bọc `<span class="score-value text-...">`. Dấu trừ là U+2212. Không có số trước thì không hiện chênh lệch |
| Trạng thái câu | "Đang luyện" `pill pill-warn`; "Đã vững" `pill pill-ok`; "Chờ chấm lại" `pill pill-info`; "Không còn luyện được" `pill pill-off` |
| Nhãn loại mới | `InterviewKind.Cv` = "Theo CV" ở `Ui`, `ClassroomUi`, mảng `kinds` của `interview-setup.js` (chỉ số 6: "Câu hỏi bám từng mục trong CV.") (TC-F7) |
| Phân trang | Chép `nav` của `Dashboard/History.cshtml` ("← Trang trước", "Trang sau →", "Trang 1 / 3") |
| Tải trang | Server render, dùng thanh `nav-progress` sẵn có. Không skeleton |
| Ngày giờ | `Ui.Time` |

### Chi tiết riêng của sản phẩm: vạch mốc 7

Một vạch ngang thang 0-10 có vạch đứng ở 7. Chấm rỗng là điểm lần đầu, chấm đặc là điểm gần nhất, đoạn nối là quãng đã đi (lùi cũng nối). Đứng yên, không animation. Chỉ dùng ở **hai** nơi: dòng câu tại `/Practice` và ô "Tiến trình câu này" tại `/Practice/Question/{id}`. Luôn kèm số bằng chữ ngay dưới.

```html
<span class="mastery score-mid" style="--a:.42;--b:.625" role="img"
      aria-label="Lần đầu 4.20, gần nhất 6.25, mốc vững 7.00"><i></i><b class="is-first"></b><b class="is-last"></b></span>
```
Chưa luyện lần nào: chỉ có `b.is-first`, bỏ `i` và `is-last`. `FirstScore = null`: không vẽ, ghi "Chưa có điểm". `--a`, `--b` xuất bằng `InvariantCulture` như hàm `Ratio` ở Dashboard.

### Menu sinh viên (`Shared/_Layout.cshtml`)

Thứ tự: Tổng quan, Luyện phỏng vấn, **Phỏng vấn theo CV**, **Luyện điểm yếu**, Lịch sử & tiến bộ, Hồ sơ · CV · JD, Lớp của tôi. Bỏ "Cài đặt AI" ở mọi vai (TC-A1, D1). Sáng mục CV khi `Interviews/Cv`, khi đó "Luyện phỏng vấn" không sáng; sáng "Luyện điểm yếu" khi controller `Practice`.

```html
<symbol id="i-cv" viewBox="0 0 24 24"><rect x="3" y="4" width="18" height="16" rx="2" /><circle cx="9" cy="10" r="2.5" /><path d="M5 17a4 4 0 0 1 8 0M16 9h2M16 13h2" /></symbol>
<symbol id="i-weak" viewBox="0 0 24 24"><circle cx="12" cy="12" r="9" /><circle cx="12" cy="12" r="4" /><path d="M12 3v3M12 18v3M3 12h3M18 12h3" /></symbol>
```

## 1. Luồng và tiêu chí

| Luồng | Các bước | TC |
|---|---|---|
| L1 Lần đầu dùng AI | Vào trang AI → thẻ đồng ý → về đúng trang | A9-A17 |
| L2 Luyện điểm yếu | Báo cáo / Timeline / Tổng quan / menu → `/Practice` → một câu → nộp → kết quả → câu tiếp theo | B13-B26 |
| L3 Câu của lớp | `/Practice` nhóm giảng viên → "Bắt đầu câu này" → như L2 → thấy đáp án gợi ý sau lần chấm đầu | C5-C11 |
| L4 Phỏng vấn theo CV | Menu / trang CV / bài tập → chọn CV, cấu hình → phân tích nếu cần → phòng → báo cáo | D1-D22 |
| L5 Giảng viên thêm câu | Trang lớp → ngân hàng → thêm theo chủ đề yếu | C1-C3, C12-C15 |
| L6 Xem tiến bộ | Báo cáo tab Tiến bộ; GV: trang sinh viên | E1-E13 |

Quyền: không phải chủ dữ liệu 404; sai vai dùng trang `Account/AccessDenied` sẵn có; chưa đăng nhập về Login. Không thiết kế trang quyền mới.

## 2. Đồng ý AI và trạng thái AI (D1)

### 2.1 Dải báo `Shared/_AiNotice.cshtml` (mới, vì 7 trang dùng chung)

Đặt ngay dưới `page-heading` ở: Create, Interviews/Cv, Room, Profile/Cv, Profile/Jd, Practice/Index, Practice/Question. Dashboard báo ngay trong hero (mục 8). Chỉ hiện **một** trạng thái, ưu tiên từ trên xuống; sẵn sàng thì không in gì. Khung: `alert support-action-row` `role="status"`.

| Trạng thái | Class | Chữ | Nút |
|---|---|---|---|
| Server chưa có AI / đang tắt | `alert-warning` | "**AI chưa sẵn sàng.** Hiện chưa tạo được câu hỏi và chưa chấm được điểm. Hãy liên hệ quản trị viên. Dữ liệu của bạn vẫn được giữ." | Không có |
| Chưa xác nhận email | `alert-warning` | "**Email chưa xác nhận.** Xác nhận {email} để dùng AI. Nội dung đang làm vẫn được giữ." | `btn-secondary btn-sm` "Xác nhận email" → `/Account/CheckEmail` |
| Chưa đồng ý / đổi nhà cung cấp | `alert-info` | "**Cần bạn đồng ý gửi dữ liệu cho {Gemini}.** Chỉ hỏi một lần." | `btn-secondary btn-sm` "Đọc và đồng ý" → trang 2.2 kèm `returnUrl` |

Ở hai trạng thái đầu, nút gửi AI `disabled` và có `aria-describedby` trỏ vào dải báo. Trạng thái thứ ba: nút gửi vẫn bấm được (server lưu nháp rồi dẫn sang 2.2), trừ Create và Cv xem 2.3.

Chữ lỗi theo mã, dùng cho JSON, SSE và `TempData` (TC-A4, A5):

| Mã | Chữ |
|---|---|
| `system_quota_daily` | "Bạn đã dùng hết lượt AI hôm nay. Lượt mới có lúc 07:00 giờ Việt Nam." |
| `system_quota_monthly` | "Bạn đã dùng hết lượt AI tháng này. Liên hệ quản trị viên nếu cần thêm." |
| `system_disabled`, `not_configured` | "AI chưa sẵn sàng. Hãy liên hệ quản trị viên." |
| `rate_limit` | "Bạn đã đạt giới hạn lượt AI trong một phút. Chờ một phút rồi thử lại." |
| `system_concurrency` | "Đang có lượt AI khác của bạn chưa xong. Chờ lượt đó hoàn tất rồi thử lại." |
| `email_unconfirmed` | "Xác nhận email để dùng AI." + nút "Xác nhận email" |
| `consent_required` | "Cần bạn đồng ý gửi dữ liệu cho {Gemini} trước khi tiếp tục." + nút "Đọc và đồng ý" |

### 2.2 Trang `/AiConsent?returnUrl=` (mới)

Mục đích: đọc một lần, đồng ý, về trang đang làm. Bố cục một cột `form-narrow`, một `card`; thân thẻ là partial `_AiConsentCard`.

```
Gửi dữ liệu cho Gemini                                   (h2 h4)
InterviewLab dùng Gemini để tạo câu hỏi và chấm điểm. Khi bạn dùng AI, các dữ liệu sau được gửi tới Gemini:
 - CV và phần phân tích CV, khi bạn phân tích CV, phỏng vấn theo CV hoặc so sánh với JD
 - Tin tuyển dụng (JD) bạn chọn
 - Câu hỏi và câu trả lời của bạn
 - Đáp án gợi ý của giảng viên, khi bạn luyện câu của lớp
Chỉ hỏi một lần. Nếu hệ thống đổi sang nhà cung cấp khác, bạn sẽ được hỏi lại. Xem [Dữ liệu của bạn].
[Đồng ý gửi dữ liệu cho Gemini] (primary)   [Để sau] (secondary, về returnUrl)
```

- Không checkbox: nút đã nêu rõ hành động. Input ẩn `provider`, `returnUrl`.
- Đổi nhà cung cấp: tiêu đề "Hệ thống đã đổi sang OpenAI", thêm câu "Trước đây bạn đồng ý gửi dữ liệu cho Gemini. Đọc lại và đồng ý để tiếp tục với OpenAI." (TC-A12)
- Nhà cung cấp đổi giữa lúc đọc: `alert-warning` "Hệ thống vừa đổi sang OpenAI. Đọc lại nội dung rồi đồng ý." (TC-A14)
- Xong: về `returnUrl` nội bộ, không hợp lệ thì về `/Dashboard`, kèm `TempData["Message"]` "Đã ghi nhận đồng ý. Bạn có thể tiếp tục." (TC-A15)

### 2.3 Không mất dữ liệu (TC-A10, A11, A13)

- Create và Interviews/Cv, GET khi chưa đồng ý: **chỉ** hiện thẻ `_AiConsentCard` thay cho form. Chưa nhập gì nên không mất gì.
- POST Create khi chưa đồng ý (nhà cung cấp vừa đổi): render lại form đủ giá trị, trên form có `alert-warning` và nút "Đọc và đồng ý (mở tab mới)" `target="_blank" rel="noopener"`. Đồng ý ở tab kia rồi bấm gửi lại. POST Cv trả JSON lỗi với cùng nút.
- Nộp bài luyện: lưu `DraftAnswer` rồi trả `redirectUrl` sang `/AiConsent`.
- Mọi ô đồng ý cũ (Create, Room, Profile/Cv, Profile/Jd, Dashboard) gỡ hết.
- Room: dải 2.1 ở đầu; gửi câu trả lời, lưu nháp, kết thúc vẫn bấm được. Đổi `roomAiSettings` thành `roomAiAction`: `consent_required` → "Đọc và đồng ý", `email_unconfirmed` → "Xác nhận email", mã khác thì ẩn. Chữ hướng dẫn mới thay đoạn nhắc Cài đặt AI:

| Mã | `nextActionTitle` | `nextActionText` |
|---|---|---|
| `consent_required` | "Cần đồng ý trước khi tiếp tục" | "Câu trả lời đã gửi vẫn được giữ. Đọc và đồng ý, rồi quay lại buổi này bấm thử lại." |
| `email_unconfirmed` | "Xác nhận email để tiếp tục" | "Buổi luyện vẫn được giữ. Xác nhận email rồi quay lại đây bấm thử lại." |
| `not_configured`, `system_disabled` và lỗi cấu hình | "AI chưa sẵn sàng" | "Buổi luyện vẫn được giữ. Liên hệ quản trị viên rồi thử lại sau." |
| quota ngày / tháng | "Đã hết lượt AI" | Dùng chữ lỗi ở 2.1 + " Buổi luyện vẫn được giữ." |

`roomStatus` khi gặp các mã trên: "Chưa dùng được AI".

## 3. Luyện điểm yếu (D2, D3)

### 3.1 `/Practice` — `Practice/Index.cshtml`

Mục đích: thấy ngay câu cần luyện nhất và vào luyện. TC-B13, B24, B25, C5, C6, C10, A8.

```
page-heading: "12 câu đang luyện · 3 câu đã vững · 18 lần luyện"          [Luyện câu tiếp theo] primary
_AiNotice
help-text: "Câu dưới 5 điểm tự vào đây sau khi chấm. Đạt từ 7 điểm ở lần luyện gần nhất thì chuyển sang Đã vững."
section-head: h2 "Đang luyện"                                   "12 câu · Trang 1 / 1"
  session-list practice-list
   ├ câu hỏi (2 dòng)               │ vạch mốc 7                         │ [Luyện câu này]
   │ nguồn · ngày · Hỏi thêm 1      │ Lần đầu 4.20 · Gần nhất 6.25 Khá   │
   │ tag tag                        │ 2 lần luyện                        │
help-text: "Vạch đứng là mốc 7 điểm. Chấm rỗng là lần đầu, chấm đặc là lần gần nhất."
section-head: h2 "Câu của giảng viên"                           "4 câu khớp chủ đề bạn đang luyện"
  session-list practice-list is-plain: câu · "Lớp PRN231" · "Khớp chủ đề: SQL Joins" · [Bắt đầu câu này]
details.practice-more: summary "Đã vững (3)" → cùng kiểu danh sách, nút "Luyện lại"
```

- Thứ tự: `LastScore ?? FirstScore` tăng dần, chưa có điểm xếp cuối, rồi câu mới trước. "Luyện câu tiếp theo" mở câu đầu còn luyện được. "Đang luyện", "Đã vững", "Câu của giảng viên" phân trang riêng 20 câu (`page`, `masteredPage`, `bankPage`).
- "Đã vững" đóng sẵn; tự mở khi không còn câu đang luyện hoặc `masteredPage > 1`. HTML luôn có đủ hai nhóm.
- Câu hỏi: `<strong class="clamp-2" id="q-{id}">`; nguồn: `session-meta` "Backend Developer · 12/11/2026" hoặc "Lớp PRN231"; chủ đề: `tag`, tối đa 4, còn lại "+3 chủ đề". Nút có `aria-describedby="q-{id}"`.
- "Bắt đầu câu này" là form POST có antiforgery; câu không còn đủ điều kiện thì 404.
- Dòng đặc biệt: có bài chờ chấm → `pill-info` "Chờ chấm lại", nút "Chấm lại bài này"; câu lớp bị khóa → `pill-off` "Không còn luyện được", nút "Xem bài làm".

| Trạng thái | Hiển thị |
|---|---|
| Chưa có câu nào | Thay toàn bộ bằng `empty-state` (icon `i-weak` trong `empty-symbol`): h2 "Chưa có câu cần luyện", p "Câu dưới 5 điểm trong buổi phỏng vấn sẽ tự vào đây sau khi chấm. Bạn cũng có thể thêm câu ở Timeline của buổi.", nút primary "Tạo buổi luyện" |
| Hết câu đang luyện, còn câu đã vững | Ở nhóm Đang luyện: `chart-empty` "Không còn câu nào đang luyện. Câu luyện lại dưới 7 điểm sẽ quay về đây." Nút đầu trang thành "Tạo buổi luyện" |
| Ở lớp mở nhưng không có câu khớp | `text-muted` "Chưa có câu nào của lớp khớp chủ đề bạn đang luyện." Không ở lớp nào thì ẩn cả nhóm |
| AI chưa sẵn sàng / chưa email / chưa đồng ý | Dải 2.1; danh sách vẫn xem đủ |

Mobile: mỗi dòng xếp một cột, câu hỏi → vạch → nút rộng hết dòng.

### 3.2 `/Practice/Question/{id}` — `Practice/Question.cshtml`

Mục đích: trả lời lại đúng câu đó, đọc kết quả, sang câu tiếp. TC-B14..B25, C7..C11, A6..A8.

Hai chế độ, mỗi chế độ một nút chính: **làm bài** (mặc định) và **kết quả** (`?attempt=n`, server chuyển tới sau khi chấm).

```
btn-back "Luyện điểm yếu"
page-heading: pill trạng thái + "Lần đầu 4.20 · Gần nhất 6.25 · 2 lần luyện"
_AiNotice
setup-layout
├ setup-main
│  [làm bài]  section.room-main  ─ room-question (câu hỏi) ─ room-answer (form)
│  [kết quả]  section.card#result
│  h2 "Các lần đã luyện"  → d-grid gap-2 các details.card.optional-section
│  h2 "Câu của giảng viên cùng chủ đề" → session-list practice-list is-plain (ẩn nếu trống)
└ aside.setup-summary > card: "Tiến trình câu này"
```

**Aside** (`setup-summary-list`): vạch mốc 7, rồi Trạng thái · Lần đầu · Gần nhất · Số lần luyện · Nguồn ("Buổi 12/11/2026", link "Xem báo cáo"; hoặc "Lớp PRN231") · Bối cảnh ("Backend Developer · Mới tốt nghiệp · Tiếng Việt · Kỹ thuật") · Rubric · Chủ đề (`tag`). Cuối: chế độ làm bài có `btn-secondary w-100` "Sang câu tiếp theo"; chế độ kết quả không có. `help-text` "Điểm luyện lại không đổi điểm của buổi phỏng vấn."

**Câu hỏi:** `question-text preserve` trong `room-question` (không bọc `room-shell`). Câu hỏi thêm: phía trên có `<details class="practice-more" open><summary>Câu gốc và phần đã trao đổi (2 lượt)</summary>`, mỗi lượt gồm `section-label` "Câu gốc" / "Hỏi thêm 1", câu hỏi, câu trả lời cũ trong `quote preserve`; bỏ qua thì ghi "Đã bỏ qua" (TC-B14).

**Form** `#practiceForm` (`data-preserve-on-limit data-rate-group="practice"`, input ẩn `OperationId`):
- `answer-toolbar`: `<label for="practiceAnswer"><strong>Câu trả lời của bạn</strong></label>`, `answer-hint` "Ý chính, cách làm, một ví dụ", `#practiceCount` "0 / 20.000 ký tự" (`aria-live` không cần; báo bằng chữ khi còn dưới 500: "Còn 480 ký tự").
- `textarea#practiceAnswer` `required maxlength="20000"`. Câu code: dùng `#codePanel` + Monaco như phòng (không có ngôn ngữ thì `plaintext`), hỏng thì lùi về textarea `code-input`; `help-text` "Code được AI review, không chạy. Nhấn Ctrl+M để dùng phím Tab rời ô code." (TC-B23). Theme sáng: Monaco dùng base `vs` thay `vs-dark`.
- `room-answer-actions`: primary "Nộp và chấm điểm".
- Rời trang khi có chữ chưa nộp: `beforeunload` mặc định của trình duyệt.

| Trạng thái làm bài | Hiển thị |
|---|---|
| Rỗng / chỉ khoảng trắng | "Nhập câu trả lời trước khi nộp." Quá dài: "Câu trả lời tối đa 20.000 ký tự." Chữ lỗi `field-validation-error`, ô có `aria-invalid`, `aria-describedby` |
| Đang chấm | Nút `is-loading`, textarea chỉ đọc, `role="status"`: "Đang chấm câu trả lời, vui lòng giữ trang mở. Bài của bạn đã được lưu." |
| Đang chấm ở tab khác (`BusyUntil`) | `alert-info` "Bài của bạn đang được chấm. Tải lại trang sau ít phút để xem kết quả." + `btn-secondary` "Tải lại trang"; textarea chỉ đọc, nút nộp tắt |
| AI lỗi | Thông báo trong form: "Chưa chấm được bài. Nội dung vẫn được giữ; bấm chấm lại khi sẵn sàng." Mã ở 2.1 dùng chữ riêng và nút kèm theo |
| Mở lại câu có bài chưa chấm | `alert-info` "Bài bạn nộp lần trước chưa được chấm. Nội dung còn trong ô bên dưới." Nút thành "Chấm lại bài này" (TC-B21) |
| 429 / 413 | `waitMessage` sẵn có / "Nội dung quá lớn. Câu trả lời tối đa 20.000 ký tự." |
| Mất quyền lúc đang nhập (TC-C11) | JSON lỗi: "Không nộp được: {lý do}. Nội dung bạn vừa nhập vẫn còn trong ô." Không JS: hiện lại trong `answer-compare` |
| Khóa (TC-C10) | Thay form bằng `alert-secondary` "Câu này không còn luyện được vì {lý do}. Bài làm và điểm cũ vẫn xem được." Không in đáp án gợi ý. Lý do: "lớp đã đóng", "bạn không còn trong lớp", "giảng viên đã ẩn câu này" |
| Nộp trùng (TC-B22) | Chuyển tới kết quả đã có, hoặc trạng thái đang chấm |

**Kết quả** `#result` (`tabindex="-1"`, nhận focus khi vào trang; partial `_PracticeResult` dùng chung với lịch sử):

```
Lần 3 · 04/12/2026 10:20
6.25 /10  Khá        +1.25 tăng so với lần 2 (5.00)
"Còn 0.75 điểm để đạt mốc vững 7."
row: Câu trả lời của bạn (answer-compare) | Gợi ý trả lời tốt hơn (answer-compare improved)
     Đáp án gợi ý của giảng viên (answer-compare, cả dòng) - chỉ câu lớp, sau lần chấm đầu, còn quyền
"Đã sửa gì, vì sao: ..."
Điểm mạnh | Cần cải thiện
details open "Điểm từng tiêu chí và dẫn chứng" → bảng 5 tiêu chí như Report
Code: alert-info "AI review code · không thực thi" như Report
[Luyện câu tiếp theo] primary   [Trả lời lại câu này] secondary
```

- Câu trạng thái: dưới 7 "Còn 0.75 điểm để đạt mốc vững 7."; vừa đạt "Đạt mốc 7. Câu đã chuyển sang Đã vững."; vẫn vững "Vẫn giữ mốc 7."; từ vững rớt xuống "Dưới 7 điểm nên câu quay về Đang luyện."
- Lần đầu của câu từ buổi: so với "điểm trong buổi (4.20)". Lần đầu của câu lớp: không có chênh lệch, ghi "Lần chấm đầu tiên".
- Hết câu: nút chính "Về danh sách luyện".
- Lịch sử: thứ tự tăng dần. Dòng đầu (câu từ buổi): "Trong buổi phỏng vấn · 4.20 Cần cải thiện" + link báo cáo. Mỗi `summary.card-body`: "Lần 2 · 03/12/2026 10:20 · 5.00 Khá · +0.80 tăng". Trống: "Chưa có lần luyện nào. Kết quả sẽ xuất hiện ở đây sau khi chấm."

## 4. Báo cáo và Timeline (D2, D5)

### 4.1 `Interviews/Report.cshtml`

**Tab "Từng câu"** (chỉ chủ buổi): cuối `card-body` của lượt có câu yếu thêm `support-action-row border-top pt-3 mt-3`: pill trạng thái + chữ + `btn-secondary btn-sm` "Luyện câu này" → `/Practice/Question/{id}`. Chữ: dưới 5 điểm "Câu dưới 5 điểm, đã tự lưu vào Luyện điểm yếu."; tự tick "Bạn đã thêm câu này vào Luyện điểm yếu." GV không thấy dòng này (TC-E10).

**Tab "Kế hoạch ôn tập"**: thay link cũ bằng "Buổi này có 3 câu trong Luyện điểm yếu." + `btn-secondary` "Mở Luyện điểm yếu" → `/Practice`. Không có câu nào thì ẩn câu chữ, giữ nút (TC-B26).

**Tab mới "Tiến bộ"** sau "Từng câu": `tab-progress`, `pane-progress`, neo `#report-progress` (TC-E1..E9, E12). Nội dung từ partial dùng chung `Shared/_ProgressCompare.cshtml` và `Shared/_WeakStats.cshtml`:

```
h2 "So với buổi trước"
"Buổi trước 12/11/2026 14:20, cùng vị trí, cấp độ, ngôn ngữ, loại phỏng vấn và rubric."  [Mở báo cáo buổi trước] secondary sm
kpi-grid:  Buổi trước 5.20 /10 | Buổi này 6.75 /10 | Chênh lệch +1.55 tăng
row: col-lg-5 chart-box radar 280px | col-lg-7 bảng "Điểm theo tiêu chí"
     Tiêu chí | Buổi trước | Buổi này | Chênh lệch        (cột số .num, 0.00)
h3 "Điểm theo chủ đề" → bảng cùng 4 cột
     chủ đề chỉ có buổi này: Chênh lệch "mới"; chỉ có buổi trước: "không hỏi ở buổi này" (text-muted), ô thiếu "—"
h2 "Luyện điểm yếu của bạn" → kpi-grid: Đang luyện 3 / 4 câu | Đã vững 1 câu | Số lần luyện 3 lần
help-text "Luyện lại chỉ đổi phần này, không đổi điểm các buổi."
```

- Radar 2 đường: buổi này `--accent` nét liền có `ChartTheme.fill`; buổi trước `--muted` nét đứt `[6,4]` không tô. Có legend dưới. Bảng tiêu chí bên cạnh là bản thay thế nên không thêm `details`. `resize()` khi `tab-progress` hiện. `aria-label` "Biểu đồ radar năm tiêu chí của buổi trước và buổi này, thang 0 đến 10".
- Giảm hoặc bằng: chỉ ghi "−0.40 giảm" / "0.00 giữ nguyên"; không chữ khen.

| Trạng thái | `chart-empty` (phần Luyện điểm yếu vẫn hiện) |
|---|---|
| Buổi đầu của bối cảnh | "Chưa có buổi trước để so. Phần này xuất hiện từ buổi hoàn chỉnh thứ hai cùng vị trí, cấp độ, ngôn ngữ, loại phỏng vấn và rubric." + `btn-secondary` "Tạo buổi luyện" (chủ buổi) |
| Báo cáo tạm thời | "Báo cáo chưa đầy đủ nên không so với buổi khác. Trả lời đủ mọi câu chính để có phần so sánh." |
| GV xem bài nộp của SV đã rời lớp | Không in tab này |
| GV của lớp | Như chủ buổi; tiêu đề cuối "Luyện điểm yếu của sinh viên" |

**Hỏi từ CV** (chỉ chủ buổi, `CvEvidence != null`): dưới câu hỏi ở "Từng câu" và ở Timeline: `<div class="quote cv-source small" tabindex="0" role="group" aria-label="Mục CV liên quan"><strong>Hỏi từ CV:</strong> ...</div>` (TC-D20).

### 4.2 `Interviews/Replay.cshtml` (Timeline)

Form đánh dấu thêm class `mark-form`. Ô "Cần luyện thêm" (TC-B7..B12):

| Trường hợp | Ô | Lý do dưới ô (`help-text mb-0`, nối `aria-describedby`) |
|---|---|---|
| Đã chấm, dưới 5 | tick + `disabled` | "Câu dưới 5 điểm luôn nằm trong danh sách luyện." |
| Từ 5, đã tick, đã luyện | tick + `disabled` | "Đã luyện 2 lần nên được giữ trong danh sách." |
| Từ 5, đã tick, có bài chờ chấm | tick + `disabled` | "Có bài đang chờ chấm nên được giữ trong danh sách." |
| Từ 5, chưa luyện | bật/tắt được | không có |
| Chưa chấm | bật/tắt được | "Nếu chọn, câu vào danh sách luyện sau khi chấm." |

Lượt có câu yếu: thêm `btn-secondary btn-sm` "Luyện câu này". Ô khóa không gửi giá trị, server tự giữ. Lưu xong: `TempData["Message"]` "Đã lưu đánh dấu."

## 5. Phỏng vấn theo CV (D4)

### 5.1 `/Interviews/Cv` — `Interviews/Cv.cshtml`

Mục đích: chọn CV, xem AI đọc được gì, vào phòng. TC-D1, D3..D7, D16..D18.

```
page-heading: "Mỗi câu chính hỏi về một mục có thật trong CV của bạn."
_AiNotice (hoặc chỉ thẻ đồng ý, xem 2.3)
[bài tập] alert-info "Bài tập: {tên}. Vị trí, cấp độ, ngôn ngữ và số câu cố định theo bài."
details.card.optional-section: summary "Tải CV khác"  → form Upload sẵn có của Profile (kèm returnUrl)
form#cvInterviewForm (data-preserve-on-limit) > setup-layout
├ setup-main
│  card setup-section 1 "Bạn muốn dùng CV nào?"
│    label "CV" select#CvProfileId: "cv-backend.pdf · 01/12/2026 09:00"
│    khối xem trước: pill "Đã phân tích"; h3 h6 "Dự án (2)", "Kinh nghiệm (1)" (ul), "Kỹ năng (6)" (tag)
│    link "Xem toàn bộ CV" → /Profile/Cv/{id}
│  card setup-section 2 "Cấu hình buổi": Vị trí, Cấp độ, Số câu chính, Ngôn ngữ, Hình thức trả lời, Phong cách người hỏi
└ aside.setup-summary: CV · Nguồn câu hỏi "2 dự án · 1 kinh nghiệm · 6 kỹ năng" · Vị trí · Cấu hình · Cách trả lời · Số câu
    [Vào phòng phỏng vấn] primary
    help-text "Hỏi dự án và kinh nghiệm trước, rồi tới kỹ năng."
```

- Mỗi CV render một `<div data-cv-items="{id}">`, JS ẩn/hiện theo select; không JS thì chỉ in khối của CV đang chọn. `interview-setup.js` dùng lại cho trang này, bỏ qua phần tử không tồn tại.
- Bài tập: 4 trường cố định hiện dạng `setup-summary-list` kèm input ẩn, không dùng select `disabled`.
- Không có JD, không có "Nội dung phỏng vấn", không có "Chủ đề muốn tập trung".

| Trạng thái | Hiển thị |
|---|---|
| Chưa có CV | Chỉ một `card` với form Upload mở sẵn: h2 "Tải CV để bắt đầu", p "PDF hoặc DOCX, tối đa 5 MB, PDF phải có chữ chọn được.", nút primary "Tải CV lên". Không in form tạo buổi |
| CV chưa phân tích | `pill-off` "Chưa phân tích", p "CV này chưa phân tích. Hệ thống phân tích khi bạn bấm Vào phòng phỏng vấn." Nguồn câu hỏi: "Có sau khi phân tích" |
| Đang gửi | Nút `is-loading`; chữ: chưa phân tích "Đang phân tích CV rồi tạo buổi, vui lòng giữ trang mở."; đã có "Đang tạo buổi, vui lòng chờ." |
| AI lỗi khi phân tích | "Chưa phân tích được CV nên chưa tạo buổi. CV và lựa chọn vẫn được giữ; hãy thử lại." hoặc chữ mã 2.1 |
| CV không có mục nào | Khối xem trước và lỗi: "AI không tìm thấy dự án, kinh nghiệm hoặc kỹ năng trong CV này. Chọn CV khác hoặc tải CV mới." |
| CV không hợp lệ | "CV không hợp lệ. Chọn lại CV trong danh sách." |
| Chạm giới hạn buổi | Chữ sẵn có của `InterviewService`, hiện trước khi gọi AI |

Mobile: một cột, tóm tắt xuống cuối như Create.

### 5.2 Phòng (`Room.cshtml` + `interview-room.js`)

Trong `room-question`, ngay trước `#questionText`: `<div id="cvSource" class="quote cv-source small" tabindex="0" role="group" aria-label="Mục CV liên quan" hidden><strong>Hỏi từ CV:</strong> <span id="cvSourceText"></span></div>`. Sự kiện `question` và `roomConfig.pending` thêm `cvEvidence`; `showQuestion` đặt chữ bằng `textContent`, null thì ẩn (câu hỏi thêm, buổi cũ). Ẩn khi đang nhận câu mới. Nhãn `room-bar` "Theo CV" đến từ `Ui.Label`. Lỗi kiểm tra CV dùng luồng lỗi sẵn có: "Chưa nhận được câu hỏi hợp lệ…" (TC-D9, D14).

### 5.3 Trang liên quan

- `Profile/Cv`: nút chính "Phỏng vấn theo CV này" → `/Interviews/Cv?cvProfileId=`. Bỏ checkbox đồng ý.
- `Profile/Jd`: "Luyện bám JD này" chỉ truyền JD. `Profile/Index` uploadHelp: "…Chỉ gửi tới {AI} khi bạn phân tích CV, so sánh với JD hoặc phỏng vấn theo CV."
- `Lecturer/CreateAssignment`: hộp thông tin đổi thành "Bài tập giữ rubric đang hoạt động tại thời điểm giao. Bài Dự án hoặc Theo CV: sinh viên chọn CV ở trang Phỏng vấn theo CV. Bài theo JD: sinh viên chọn JD khi tạo buổi. Bài nộp muộn vẫn được lưu và có nhãn riêng."
- `Classes/Assignment`: giữ nút, chỉ đổi đích khi loại là Dự án hoặc Theo CV.

### 5.4 `Interviews/Create.cshtml` sau khi bỏ CV (TC-D2)

- "Nội dung phỏng vấn" không còn Dự án, Theo CV. Dưới `kindHelp` thêm: "Muốn được hỏi theo dự án và kinh nghiệm của bạn? [Phỏng vấn theo CV]".
- `optional-section`: "Thêm tin tuyển dụng hoặc chủ đề muốn ôn · Tùy chọn"; JD và Chủ đề mỗi ô `col-12`; help "Luyện theo tin tuyển dụng cần chọn JD."; nút "Quản lý tin tuyển dụng →".
- Bỏ `consent-panel`. `interview-setup.js`: bỏ `field('CvProfileId')`, `kind === 2`.

## 6. Ngân hàng câu hỏi của lớp (D3)

Lối vào: `Lecturer/Details` thêm vào `page-actions` `btn-secondary` "Ngân hàng câu hỏi". Class và bố cục lấy từ `Admin/Questions.cshtml`, `Admin/Question.cshtml`.

### 6.1 `Lecturer/Questions?classId=` (TC-C1, C3, C12, C13, C15, C18)

```
btn-back "{Tên lớp}"
page-heading: "Câu hiện ở Luyện điểm yếu của sinh viên khi trùng chủ đề họ đang luyện. Đáp án gợi ý chỉ hiện sau lần chấm đầu."   [Thêm câu hỏi] primary
card "Chủ đề lớp đang yếu" → table: Chủ đề | TB lớp /10 | Số mẫu | Câu đang bật | [Thêm câu cho chủ đề này] secondary sm
toolbar: ô tìm "Nội dung hoặc chủ đề" · select "Tất cả / Đang bật / Đang ẩn" · [Lọc câu hỏi] secondary
card mb-3 mỗi câu: meta · nội dung preserve · tag · pill · "8 sinh viên đã luyện · 14 lần"
   details "Đáp án gợi ý" · menu-dots: Sửa / Ẩn khỏi sinh viên (hoặc Bật lại) / Xóa
phân trang
```

- Chủ đề yếu: lấy từ số liệu `Skills` của lớp, điểm trung bình dưới 7, thấp nhất trước, tối đa 5. "Thêm câu cho chủ đề này" mở 6.2 điền sẵn chủ đề. Chưa có số liệu: `text-muted` "Chưa có câu được chấm gắn chủ đề. Gợi ý xuất hiện khi sinh viên có báo cáo."
- Pill: `pill-ok` "Đang bật", `pill-off` "Đang ẩn". Chưa ai luyện: "Chưa có sinh viên luyện". Số sinh viên = số SV có ít nhất một lần được chấm.
- Xóa, `data-confirm`: chưa ai bắt đầu "Xóa câu hỏi này? Chưa sinh viên nào bắt đầu câu này."; đã có "Câu này đã có sinh viên bắt đầu nên sẽ được ẩn thay vì xóa. Bài làm vẫn được giữ."
- Thông báo (`TempData["ClassMessage"]`): "Đã thêm câu hỏi.", "Đã lưu câu hỏi.", "Đã ẩn câu hỏi khỏi sinh viên.", "Đã bật lại câu hỏi.", "Đã xóa câu hỏi.", "Đã ẩn câu hỏi vì đã có sinh viên luyện. Bài làm của sinh viên vẫn được giữ."

| Trạng thái | Hiển thị |
|---|---|
| Chưa có câu | `chart-empty` "Lớp chưa có câu hỏi. Thêm câu cho chủ đề lớp đang yếu để sinh viên luyện." + `btn-secondary` "Thêm câu hỏi" |
| Lọc không ra | "Không tìm thấy câu hỏi phù hợp." |
| Lớp đã đóng | `alert-secondary` "Lớp đã đóng. Bạn xem được câu hỏi nhưng không thêm, sửa hoặc xóa được." Ẩn nút thêm và `menu-dots` |

### 6.2 `Lecturer/Question?classId=&id=` (TC-C1, C2, C14)

`btn-back` "Ngân hàng câu hỏi" · `card form-narrow` · lỗi từng trường theo kiểu `Err()`/`is-invalid`/`invalid-feedback` của CreateAssignment, hộp tổng "Chưa lưu được câu hỏi, còn 2 mục cần sửa:".

| Trường | Ghi chú |
|---|---|
| Câu hỏi | textarea 6 dòng, tối đa 4.000 |
| Đáp án gợi ý | textarea 8 dòng, tối đa 5.000. Help "AI dùng để tham chiếu khi chấm. Sinh viên thấy sau lần chấm đầu." |
| Chủ đề | Help "Ngăn cách bằng dấu phẩy, tối đa 15 chủ đề, mỗi chủ đề tối đa 60 ký tự. Lớp đang yếu: SQL Joins, REST API." (bỏ câu sau nếu không có) |
| Vị trí · Cấp độ · Ngôn ngữ · Loại | Loại chỉ có Kỹ thuật, Hành vi / HR, Tổng hợp, Câu hỏi code |
| Hiện cho sinh viên trong lớp | checkbox |

Nút primary "Lưu câu hỏi". Lỗi: "Nhập câu hỏi.", "Nhập đáp án gợi ý.", "Nhập ít nhất một chủ đề.", "Mỗi chủ đề tối đa 60 ký tự.", "Tối đa 15 chủ đề.", "Chọn vị trí đang mở.", "Loại này không dùng được cho câu của lớp."

Đã có sinh viên bắt đầu: ô Câu hỏi, Vị trí, Cấp độ, Ngôn ngữ, Loại `readonly`/hiện dạng chữ, help "Đã có sinh viên bắt đầu nên không sửa được phần này. Muốn đổi thì thêm câu mới." Help của Đáp án gợi ý thêm "Đáp án mới áp dụng cho lần chấm sau."

## 7. Tiến bộ ở trang sinh viên của giảng viên — `Lecturer/Student.cshtml` (D5)

TC-E10, E11, E13. Thứ tự:

1. `_WeakStats` (`kpi-grid` 3 ô như 4.1), tiêu đề "Luyện điểm yếu của sinh viên". Không link, không nội dung bài luyện.
2. Card "Tiến bộ qua các buổi" sẵn có: tách đường theo đủ năm yếu tố, nhãn thêm loại phỏng vấn, chú thích "Tách đường theo vị trí, cấp độ, ngôn ngữ, loại phỏng vấn và rubric." Bảng số liệu thêm loại vào cột Bối cảnh.
3. Card mới "Buổi gần nhất so với buổi trước": `_ProgressCompare` cho buổi hoàn chỉnh mới nhất. Không có buổi trước: cùng chữ trống ở 4.1, bỏ nút.
4. Danh sách buổi sẵn có: buổi so được thêm dòng "+1.55 tăng so với 5.20 (12/11/2026)"; chi tiết tiêu chí xem trong báo cáo buổi đó.

`Interviews/Compare`: điều kiện `same` thêm loại; câu cảnh báo thêm "loại phỏng vấn". `Dashboard`: biểu đồ Tiến bộ tách thêm theo loại và rubric.

## 8. Tổng quan — `Dashboard/Index.cshtml` (TC-A8, B26, C16)

- Hero: bỏ "Kết nối AI". AI chưa sẵn sàng: h2 "AI chưa sẵn sàng", p "Hiện chưa tạo được câu hỏi và chưa chấm được điểm. Hãy liên hệ quản trị viên; lịch sử và báo cáo vẫn xem được.", chỉ nút phụ ("Mở buổi đang dở" nếu có, "Xem lịch sử"). Chưa xác nhận email: h2 "Xác nhận email để bắt đầu", nút chính "Xác nhận email". Chưa đồng ý: hero như thường (hỏi khi vào Create).
- `hero-steps`: "Tạo buổi luyện" (is-current) · "Trả lời 5 câu" · "Xem báo cáo".
- Card trái `#practice`: đổi tiêu đề thành "Chủ đề điểm thấp nhất", giữ `capsule-bars`.
- Card phải `bento-span2 bento-practice` thay form: h2 "Luyện điểm yếu"; `kpi-value` 12 + `kpi-unit` "câu đang luyện"; p "3 câu đã vững · 4 câu của lớp khớp chủ đề" (bỏ vế bằng 0); `kpi-hint` "Tính trên mọi vị trí và cấp độ."; `btn-secondary w-100` "Mở Luyện điểm yếu" → `/Practice` (hero giữ nút chính). Hiện cả khi chưa có chủ đề; khi đó card trái `bento-span2`.
- Trạng thái card phải: hết câu đang luyện "0 câu đang luyện" + p "Không còn câu nào đang luyện."; chưa có câu nào: p "Câu dưới 5 điểm sẽ tự vào đây sau khi chấm.", không nút.
- "Câu hỏi trong ngân hàng nên ôn" giữ nguyên.

Chữ khác: Admin xóa SV có câu yếu: "Không xóa được vì sinh viên đã có dữ liệu luyện tập. Hãy khóa tài khoản thay vì xóa." (TC-F11). Dữ liệu của bạn: "Khi bạn dùng AI lần đầu, hệ thống hỏi bạn một lần trước khi gửi dữ liệu tới {AI}. Ứng dụng dùng kết nối AI chung của đơn vị vận hành." (TC-A18).

## 9. Màn hình, theme, bàn phím, trình đọc

- **360:** mọi lưới về 1 cột; nút dòng và nút nộp rộng hết dòng; bảng trong `table-responsive` (`tabindex="0"` + `aria-label` khi cuộn ngang). **768:** `setup-layout` 1 cột (< 992). **1280:** 2 cột, aside dính.
- **Vùng chạm:** `.btn` 48px, `nav-item` và `menu-dots` 44px sẵn có; `mark-form` 44px; `summary` có đệm 12px trên dưới.
- **Theme:** chỉ token; chữ điểm và chênh lệch đo lại ≥ 4.5:1 ở cả hai theme, nhất là trên `--surface-2`. Monaco theo 3.2. Đổi theme: `chart-theme.js` đã tự đổi màu dataset.
- **Bàn phím:** thứ tự Tab theo bố cục; vào trang kết quả focus `#result`; lỗi form focus ô đầu tiên sai; không bẫy Tab (Ctrl+M trong Monaco).
- **Trình đọc:** chấm bài báo qua `role="status"` của form; lỗi trang `role="alert"`; vạch mốc 7 `role="img"` có số; cột "Thao tác" có `visually-hidden`; số chênh lệch luôn kèm chữ.
- **Tắt JS:** mọi form POST thường và render lại đủ giá trị; tab Báo cáo hiện tất cả.

## 10. Bàn giao cho dev

### CSS mới (cuối `site.css`)

```css
.mastery{position:relative;display:block;height:16px}
.mastery::before{content:"";position:absolute;inset:6px 0;border-radius:2px;background:color-mix(in srgb,var(--text) 8%,transparent)}
.mastery::after{content:"";position:absolute;inset-block:0;left:calc(.7*(100% - 12px) + 5px);width:2px;background:var(--text)}
.mastery i{position:absolute;inset-block:6px;left:calc(min(var(--a),var(--b))*(100% - 12px) + 6px);width:calc(max(var(--a) - var(--b),var(--b) - var(--a))*(100% - 12px));background:currentColor}
.mastery b{position:absolute;top:2px;width:12px;height:12px;border:2px solid currentColor;border-radius:50%;background:var(--surface-1)}
.mastery .is-first{left:calc(var(--a)*(100% - 12px))}
.mastery .is-last{left:calc(var(--b)*(100% - 12px));background:currentColor}
.practice-list li{grid-template-columns:minmax(0,1fr) 14rem auto}
.practice-list.is-plain li{grid-template-columns:minmax(0,1fr) auto}
.practice-more>summary{padding-block:12px}
.clamp-2{display:-webkit-box;-webkit-box-orient:vertical;-webkit-line-clamp:2;overflow:hidden}
.cv-source{max-height:6rem;overflow:auto;overflow-wrap:anywhere}
.room-answer .code-input{font-family:var(--font-mono);font-size:.9375rem;white-space:pre;overflow-x:auto;tab-size:4}
.mark-form .form-check{display:flex;align-items:center;min-height:44px}
@container (max-width:900px){.practice-list li,.practice-list.is-plain li{grid-template-columns:minmax(0,1fr)}.practice-list .btn{grid-column:1;grid-row:auto;justify-self:start}}
@media(max-width:767px){.practice-list .btn{justify-self:stretch}}
```
Sửa một selector cũ: `.bento-practice .btn-primary` → `.bento-practice .btn`. Gỡ CSS `.ai-*` chỉ dùng cho Cài đặt AI sau khi grep xác nhận không còn nơi dùng.

### View / partial mới

`AiConsent/Index`, `Practice/Index`, `Practice/Question`, `Interviews/Cv`, `Lecturer/Questions`, `Lecturer/Question`, `Shared/_AiNotice`, `Shared/_AiConsentCard`, `Shared/_ProgressCompare`, `Shared/_WeakStats`, `Practice/_PracticeResult`, `Practice/_PracticeRow`. Lý do: mỗi partial dùng từ hai nơi trở lên. Helper mới: `Ui.Delta`.

### id / JS

- id mới: `practiceForm`, `practiceAnswer`, `practiceCount`, `result`, `cvInterviewForm`, `cvSource`, `cvSourceText`, `roomAiAction` (thay `roomAiSettings`), `tab-progress`, `pane-progress`, `report-progress`, `progressRadar`, `progressCompareData`.
- File mới `wwwroot/js/practice.js`: đếm ký tự, Monaco, `beforeunload`, focus `#result`.
- `request-feedback.js` (thuộc tính tùy chọn, mặc định như cũ): `data-busy-text`; `data-timeout-seconds`; khi bận thì `alert-info` và textarea `readOnly`, lỗi mới `alert-warning`; lỗi có `actionUrl` nội bộ + `actionText` (tùy chọn `newTab`) thì thêm link `btn-secondary btn-sm`.
- `AjaxRedirectFilter`: thêm Practice (nộp bài), Interviews (Cv), Profile Upload có `returnUrl`. Lỗi của form AJAX trả JSON 4xx `{message, code, actionUrl?, actionText?}`, không trả HTML.
- `interview-setup.js`: bỏ CV, thêm nhãn 6, xem trước CV, bỏ qua phần tử thiếu. `interview-room.js`: `cvSource`, `roomAiAction`, chữ mới ở 2.3.

### Lưu ý dễ sai

1. `enhanceForm` đang hủy sau 90 giây, trong khi AI có thể chờ 90 giây mỗi lần và thử lại 2 lần. Form luyện và form CV đặt `data-timeout-seconds` bằng thời gian giữ `BusyUntil`.
2. Textarea gửi `\r\n`, `maxlength` đếm `\n`. Server đổi về `\n` trước khi đếm 20.000 và trước khi kiểm tra dẫn chứng nguyên văn (TC-B16, B20).
3. Đáp án gợi ý không được nằm trong HTML, `data-*` hay JSON trước lần chấm đầu hoặc khi khóa (TC-C7, C10).

### Điểm cần chọn (đề xuất của Designer ở trước)

| # | Đề xuất | Phương án khác |
|---|---|---|
| 1 | Đường dẫn `/Interviews/Cv` và `/AiConsent` | Controller riêng cho CV |
| 2 | "Đã vững" đóng sẵn cuối trang | Hai nhóm cùng mở |
| 3 | Trang SV của GV so chi tiết buổi gần nhất, buổi khác chỉ có điểm tổng và chênh lệch | Chọn buổi bất kỳ ngay trên trang |
| 4 | Câu lớp đã có SV: khóa cả vị trí, cấp độ, ngôn ngữ, loại | Chỉ khóa nội dung (đúng chữ TC-C14) |
| 5 | Câu Code dùng Monaco như phòng | Textarea mono, bớt JS |

## PM đã chốt

1. Đường dẫn `/Interviews/Cv`; trang đồng ý theo đường dẫn D1 đã làm.
2. Nhóm "Đã vững" đóng sẵn ở cuối trang.
3. Trang sinh viên của giảng viên: chi tiết buổi gần nhất, các buổi khác chỉ điểm tổng và chênh lệch.
4. Câu lớp đã có sinh viên bắt đầu: khóa nội dung, vị trí, cấp độ, ngôn ngữ, loại. Vẫn sửa chủ đề, đáp án gợi ý, bật/tắt.
5. Câu Code ở trang luyện dùng textarea mono (`code-input`), không dùng Monaco.
