# Mô hình dữ liệu đang triển khai

Tài liệu phản ánh entity và cấu hình hiện tại trong `Models.cs`, `ApplicationUser.cs`, `UserAiSettings.cs`, `AppDbContext.cs` cùng tám migration tới **`20261204030242_AddWeakPracticeCvAndClassBank`**. Tên trong sơ đồ là **tên bảng SQL** từ `DbSet`; `Sessions` là `InterviewSession`, `Turns` là `InterviewTurn`, `Questions` là `QuestionBank`, `Classes` là `Classroom`.

Bộ StarUML/PDF/SQL `InterviewLab-UseCase-ERD-SQL.zip` bàn giao trước là ảnh chụp phiên bản cũ. Với bản hiện tại, dùng migrations trong source để tạo/cập nhật database hoặc xuất SQL mới.

**Cập nhật 04/12/2026** (migration `20261204030242_AddWeakPracticeCvAndClassBank`):

- Bảng mới `WeakQuestions` (câu cần luyện của sinh viên) và `PracticeAttempts` (từng lần luyện lại). Migration `AddPracticeVariant` thêm `VariantQuestion` cho cả hai bảng. Migration `AddPracticeRound` thêm `PracticeRounds` (buổi luyện điểm yếu của một buổi gốc) và `PracticeAttempts.PracticeRoundId`.
- `AspNetUsers` thêm `AiConsentProvider`, `AiConsentAt`: nhà cung cấp AI người dùng đã đồng ý và thời điểm đồng ý.
- `Sessions` thêm `UsesCvItems` (buổi phỏng vấn theo CV hỏi theo từng mục CV); `Turns` thêm `CvEvidence` (mục CV mà câu hỏi dựa vào, chỉ chủ buổi thấy).
- Enum `InterviewKind` có thêm giá trị `Cv = 6` ("Theo CV").
- `Positions` có thêm một dòng ẩn tên "Theo CV" (`IsActive = 0`), server tự tạo lần đầu có sinh viên tạo buổi CV không thuộc bài tập (05/12/2026). Không đổi cấu trúc bảng; trang luyện thường và trang giao bài chỉ liệt kê vị trí đang mở nên không thấy dòng này.
- `Questions` thêm `ClassId` (khóa ngoại nullable tới `Classes`) và `SuggestedAnswer`. **Hai cột này có trong DB nhưng ứng dụng chưa dùng**: mọi câu hỏi hiện là ngân hàng chung, `ClassId` luôn `NULL`.
- `UserAiSettings` vẫn còn trong DB nhưng ứng dụng không đọc hay ghi nữa (người dùng không nhập key trên web).

Các trường mô tả dưới đây là trường chính để đọc sơ đồ, không thay thế migration đầy đủ. Identity có thêm bảng claim, token, external login và role claim theo chuẩn ASP.NET Core Identity.

## Hồ sơ, phỏng vấn và đánh giá

```mermaid
erDiagram
    AspNetUsers ||--o| StudentProfiles : profile
    AspNetUsers ||--o| UserAiSettings : unused_legacy
    AspNetUsers ||--o{ CvProfiles : owns
    AspNetUsers ||--o{ JobDescriptions : owns
    AspNetUsers ||--o{ Sessions : practices
    CvProfiles o|--o{ JobDescriptions : compared_cv
    CvProfiles o|--o{ Sessions : selected_cv
    JobDescriptions o|--o{ Sessions : selected_jd
    Positions ||--o{ Sessions : targets
    RubricVersions ||--|{ RubricCriteria : defines
    RubricVersions ||--o{ Sessions : freezes_rubric
    Sessions ||--o{ Turns : contains
    Turns o|--o{ Turns : parent_and_root
    Turns ||--o| TurnEvaluations : evaluated
    TurnEvaluations ||--o{ TurnScores : criteria_scores
    RubricCriteria ||--o{ TurnScores : criterion
    Turns ||--o| DeliveryMetrics : measured
    Sessions ||--o| Evaluations : final_report
    AspNetUsers ||--o{ AiRequestLogs : makes
    Sessions o|--o{ AiRequestLogs : usage

    AspNetUsers {
        string Id PK
        string Email
        string FullName
        bool LockoutEnabled
        datetimeoffset LockoutEnd
        bool EmailConfirmationRequired
        datetimeoffset ConfirmationEmailRequestedAt
        string AiConsentProvider
        datetimeoffset AiConsentAt
    }
    UserAiSettings {
        string UserId PK,FK
        bool UsePersonalSettings
        string Provider
        string ProtectedGeminiApiKey
        string ProtectedOpenAiApiKey
        string GeminiModel
        string OpenAiModel
        datetimeoffset UpdatedAt
        rowversion RowVersion
    }
    StudentProfiles {
        string UserId PK,FK
        string FullName
        string University
        string Major
        int AcademicYear
    }
    Positions {
        int Id PK
        string Name UK
        string Description
        bool IsActive
    }
    CvProfiles {
        int Id PK
        string StudentId FK
        string FileName
        string ExtractedText
        string AnalysisJson
        datetimeoffset CreatedAt
    }
    JobDescriptions {
        int Id PK
        string StudentId FK
        int ComparedCvId FK
        string Title
        string Company
        string Content
        string SourceUrl
        string SkillGapJson
    }
    RubricVersions {
        int Id PK
        string Name UK
        bool IsActive
        datetimeoffset CreatedAt
    }
    RubricCriteria {
        int Id PK
        int RubricVersionId FK
        string Code
        string Name
        string Description
        decimal Weight
    }
    Sessions {
        guid Id PK
        string StudentId FK
        int PositionId FK
        int CvProfileId FK
        int JobDescriptionId FK
        int RubricVersionId FK
        string CvSnapshot
        string JdSnapshot
        string SkillGapSnapshotJson
        bool UsesCvItems
        string FocusSkills
        string AiProvider
        int Level
        int Language
        int Kind
        int PlannedQuestionCount
        int Status
        bool EndedEarly
        guid OperationId
        datetimeoffset BusyUntil
        rowversion RowVersion
    }
    Turns {
        guid Id PK
        guid SessionId FK
        guid RootTurnId FK
        guid ParentTurnId FK
        int SequenceNumber
        int MainQuestionNumber
        int FollowUpDepth
        string Question
        string SkillTags
        string Answer
        string DraftAnswer
        string SpeechEventsJson
        bool IsCoding
        string CodeLanguage
        string CvEvidence
        int Status
        bool Starred
        bool NeedsPractice
    }
    TurnEvaluations {
        guid TurnId PK,FK
        decimal OverallScore
        string StrengthsJson
        string ImprovementsJson
        string BetterAnswer
        string ChangesExplanation
        string CodeReviewJson
    }
    TurnScores {
        int Id PK
        guid TurnId FK
        int RubricCriterionId FK
        decimal Score
        string Feedback
        string Evidence
    }
    Evaluations {
        guid SessionId PK,FK
        decimal OverallScore
        int ReadinessScore
        string Verdict
        string Reason
        decimal CompletionRate
        bool IsProvisional
        string SummaryJson
        string Model
        string PromptVersion
    }
    DeliveryMetrics {
        guid TurnId PK,FK
        int WordCount
        double WordsPerMinute
        double ThinkingSeconds
        double SpeakingSeconds
        int LongPauseCount
        int FillerCount
        string FillerDetailsJson
        string Availability
    }
    AiRequestLogs {
        bigint Id PK
        string UserId FK
        guid SessionId FK
        string Provider
        string KeySource
        datetimeoffset DispatchedAt
        string Model
        string Operation
        string Status
        int AttemptNumber
        int InputTokens
        int OutputTokens
        int ThinkingTokens
        decimal EstimatedCostUsd
        bigint DurationMs
    }
```

`Sessions` còn lưu enum hình thức, persona và các thời điểm tạo/bắt đầu/kết thúc. `Kind` là `InterviewKind`: `Technical = 0`, `Behavioral = 1`, `Project = 2`, `JobDescription = 3`, `Mixed = 4`, `Coding = 5`, `Cv = 6`. Trang tạo buổi thường không nhận `Project` và `Cv`; buổi theo CV tạo ở `/Interviews/Cv`. Buổi `Project` cũ vẫn đọc được. `Turns` lưu thời điểm hiển thị câu hỏi/bắt đầu trả lời/nộp. Những thời điểm tính từ browser có thể vắng mặt nếu không có telemetry hợp lệ. Trường có kiểu không-null trong sơ đồ vẫn có thể nullable trong schema; xem bảng nullable quan trọng phía dưới hoặc migration để xác nhận.

## Luyện điểm yếu

```mermaid
erDiagram
    AspNetUsers ||--o{ WeakQuestions : practices
    Turns |o--o| WeakQuestions : source_turn
    Questions |o--o{ WeakQuestions : unused_bank_source
    Positions ||--o{ WeakQuestions : context
    RubricVersions ||--o{ WeakQuestions : context
    WeakQuestions ||--o{ PracticeAttempts : attempts
    Sessions ||--o{ PracticeRounds : practice_rounds
    PracticeRounds |o--o{ PracticeAttempts : round_attempts

    WeakQuestions {
        int Id PK
        string StudentId FK
        guid SourceTurnId FK,UK
        int QuestionBankId FK
        int PositionId FK
        int Level
        int Language
        int Kind
        int RubricVersionId FK
        string Question
        string VariantQuestion
        string SkillTags
        bool IsCoding
        string CodeLanguage
        decimal FirstScore
        decimal LastScore
        int AttemptCount
        int Status
        datetimeoffset CreatedAt
        datetimeoffset MasteredAt
        string DraftAnswer
        guid OperationId
        datetimeoffset BusyUntil
        rowversion RowVersion
    }
    PracticeRounds {
        int Id PK
        guid SessionId FK
        datetimeoffset CreatedAt
    }
    PracticeAttempts {
        int Id PK
        int WeakQuestionId FK
        int PracticeRoundId FK
        int AttemptNumber
        string VariantQuestion
        string Answer
        decimal OverallScore
        string ResultJson
        string Model
        datetimeoffset CreatedAt
    }
```

Câu dưới 5 điểm tự thành một dòng `WeakQuestions` sau khi chấm; câu từ 5 điểm vào khi sinh viên tick "Cần luyện thêm". Mỗi lượt chỉ có tối đa một dòng (`SourceTurnId` unique khi khác `NULL`). `Status`: `Practicing = 0`, `Mastered = 1`. Đạt từ 7 ở câu gốc thì AI ra câu tương tự, lưu vào `VariantQuestion`; đạt từ 7 ở câu tương tự mới là `Mastered`, dưới 7 thì xóa `VariantQuestion` để quay về câu gốc. `PracticeAttempts.VariantQuestion` ghi câu tương tự đã trả lời (`NULL` là câu gốc). Bối cảnh (vị trí, cấp độ, ngôn ngữ, loại, rubric) được chụp từ buổi gốc. `QuestionBankId` dành cho câu lấy từ ngân hàng nhưng **chưa dùng**; check constraint chỉ cho một trong hai nguồn. Luyện lại chỉ ghi `PracticeAttempts` và cập nhật `WeakQuestions`, không sửa `TurnEvaluations` hay `Evaluations` của buổi gốc.

**Buổi luyện điểm yếu và tiến bộ.** "Luyện cả buổi này" tạo một dòng `PracticeRounds` cho buổi gốc, hoặc tiếp tục buổi luyện mới nhất khi còn câu chưa làm. Câu của một buổi luyện là các `WeakQuestions` có lượt gốc thuộc buổi đó và `CreatedAt <= PracticeRounds.CreatedAt`, theo thứ tự lượt; câu thêm sau không lọt vào buổi luyện cũ. Lần nộp trong buổi luyện ghi `PracticeAttempts.PracticeRoundId`; luyện lẻ để `NULL`. Phần Tiến bộ tính khi đọc: mỗi câu lấy `FirstScore` làm lần đầu và lần nộp câu gốc mới nhất trong buổi luyện (`VariantQuestion IS NULL`) làm lần luyện; lần nộp câu tương tự hiện riêng, không vào chênh lệch. Không còn so hai buổi phỏng vấn khác nhau.

## Ngân hàng câu hỏi, lớp và bài tập

```mermaid
erDiagram
    AspNetUsers ||--o{ AspNetUserRoles : has_roles
    AspNetRoles ||--o{ AspNetUserRoles : assigns
    Positions ||--o{ Questions : groups
    Classes |o--o{ Questions : unused_class_id
    Questions ||--o{ QuestionSkillTags : tagged
    SkillTags ||--o{ QuestionSkillTags : describes
    AspNetUsers ||--o{ Classes : teaches
    Classes ||--o{ ClassMembers : contains
    AspNetUsers ||--o{ ClassMembers : joins
    Classes ||--o{ ClassBans : blocks_rejoin
    Classes ||--o{ Assignments : gives
    Positions ||--o{ Assignments : targets
    RubricVersions ||--o{ Assignments : freezes_rubric
    Assignments ||--o{ AssignmentSubmissions : receives
    AspNetUsers ||--o{ AssignmentSubmissions : submits
    Sessions ||--o| AssignmentSubmissions : submitted_once
    Classes ||--o{ LecturerComments : context
    AspNetUsers ||--o{ LecturerComments : writes
    Sessions ||--o{ LecturerComments : feedback

    Questions {
        int Id PK
        int PositionId FK
        string Content
        int Level
        int Language
        int Kind
        string CompanyType
        bool IsActive
        int ClassId FK
        string SuggestedAnswer
    }
    SkillTags {
        int Id PK
        string Name UK
    }
    QuestionSkillTags {
        int QuestionBankId PK,FK
        int SkillTagId PK,FK
    }
    Classes {
        int Id PK
        string LecturerId FK
        string Name
        string JoinCode UK
        bool IsActive
        datetimeoffset CreatedAt
    }
    ClassMembers {
        int ClassId PK,FK
        string StudentId PK,FK
        datetimeoffset JoinedAt
    }
    ClassBans {
        int ClassId PK,FK
        string StudentId PK
        datetimeoffset BannedAt
    }
    Assignments {
        int Id PK
        int ClassId FK
        int PositionId FK
        int RubricVersionId FK
        string Title
        string Instructions
        datetimeoffset DueAt
        int Level
        int Language
        int Kind
        int QuestionCount
        datetimeoffset CreatedAt
    }
    AssignmentSubmissions {
        int Id PK
        int AssignmentId FK
        string StudentId FK
        guid SessionId FK,UK
        int AttemptNumber
        datetimeoffset SubmittedAt
        bool IsLate
    }
    LecturerComments {
        int Id PK
        int ClassId FK
        string LecturerId FK
        guid SessionId FK
        string Content
        datetimeoffset CreatedAt
    }
```

## Quyết định thiết kế so với ERD gợi ý ban đầu

| Quyết định | Lý do và hệ quả |
|---|---|
| `RubricVersion` + `RubricCriterion` thay một bảng tiêu chí duy nhất | Thay trọng số không làm thay đổi kết quả hoặc cấu hình bài tập cũ; chỉ một version active |
| Tách `TurnEvaluation` khỏi `Evaluation` toàn buổi | Lưu điểm từng lượt, viết lại và code review; lần chấm tiếp tục dùng kết quả đã lưu thay vì chấm lại tất cả |
| `Turns.SkillTags` là chuỗi phân cách bằng dấu phẩy | Lưu tag AI tại thời điểm hỏi độc lập ngân hàng; chuẩn hóa nhiều-nhiều chỉ dùng cho ngân hàng câu hỏi |
| `SpeechEventsJson` nằm trong `Turns` | Lưu các cửa sổ sự kiện microphone/nhận dạng đã kiểm tra; không có bảng audio hay file audio |
| CV/JD được chụp vào `CvSnapshot`, `JdSnapshot` | Nội dung dùng để phỏng vấn không thay đổi theo tài liệu về sau |
| `SkillGapSnapshotJson` nullable trong `Sessions` | Chỉ chụp kết quả so sánh JD khi CV đang chọn trùng `ComparedCvId`; AI đặt câu hỏi nhận bản chụp này, không dùng skill gap của một CV khác |
| `AiRequestLog.SessionId` tùy chọn | Phân tích CV hoặc skill gap cũng dùng AI nhưng không thuộc buổi phỏng vấn |
| Giữ bảng `UserAiSettings` dù không dùng | Bản trước lưu key cá nhân đã mã hóa ở đây. Ứng dụng nay chỉ dùng key chung trong cấu hình máy chủ; bảng được giữ để không xóa dữ liệu khi nâng cấp |
| Đồng ý AI lưu trên `AspNetUsers` | Một tài khoản đồng ý một lần cho nhà cung cấp đang dùng; đổi nhà cung cấp thì `AiConsentProvider` không khớp và ứng dụng hỏi lại |
| `WeakQuestions` chụp lại câu hỏi và bối cảnh | Danh sách luyện không đổi khi câu hỏi hay vị trí gốc thay đổi |
| `PracticeAttempts` tách khỏi `TurnEvaluations` | Điểm luyện lại không làm đổi điểm buổi hay báo cáo |
| Tiến bộ tính khi đọc từ `PracticeRounds` và `PracticeAttempts` | Chỉ lưu buổi luyện và lần nộp; trung bình, chênh lệch tính lại mỗi lần xem nên không phải đồng bộ |
| Không xóa dây chuyền bản ghi nghiệp vụ | Giữ bằng chứng học tập và tránh multiple cascade paths của SQL Server; dịch vụ kiểm tra liên kết trước khi xóa |
| `AssignmentSubmission.SessionId` unique | Một buổi chỉ nộp một lần cho một bài; lần luyện lại là một session mới |

## Ràng buộc quan trọng

- `StudentProfiles.UserId`, `UserAiSettings.UserId` (không dùng), `TurnEvaluations.TurnId`, `Evaluations.SessionId`, `DeliveryMetrics.TurnId` vừa là khóa chính vừa là khóa ngoại cho quan hệ một-một.
- Unique: tên vị trí, tên skill, tên rubric, một rubric đang active; `(RubricVersionId, Code)`; `(SessionId, SequenceNumber)`; `(TurnId, RubricCriterionId)`; mã lớp; `(AssignmentId, StudentId, AttemptNumber)`; `WeakQuestions.SourceTurnId` khi khác `NULL`; `(StudentId, QuestionBankId)` khi khác `NULL`; `(WeakQuestionId, AttemptNumber)`.
- Khóa chính ghép: `ClassMembers(ClassId, StudentId)` và `QuestionSkillTags(QuestionBankId, SkillTagId)`.
- Check constraint: câu chính/bài tập 5–10; follow-up depth 0–2; thứ tự câu dương; điểm 0–10 (cả `FirstScore`, `LastScore`, `PracticeAttempts.OverallScore`); readiness 0–100; completion 0–100; trọng số, delivery và `AttemptCount` không âm; số lần luyện dương; `WeakQuestions` có đúng một nguồn (`SourceTurnId` hoặc `QuestionBankId`).
- `RowVersion`, `OperationId`, `BusyUntil` (ở `Sessions` và `WeakQuestions`) hỗ trợ kiểm soát thao tác đồng thời. Các quy tắc chủ sở hữu, đúng cấu hình bài nộp, quyền giảng viên và tính đầy đủ của JSON được kiểm tra tại service/server, không chỉ dựa vào UI.
- Các khóa ngoại nghiệp vụ có `DeleteBehavior.NoAction`; xóa trực tiếp bản ghi được tham chiếu sẽ bị SQL Server từ chối.
- `UserAiSettings.UserId` dùng `ON DELETE CASCADE`; bảng còn `CK_UserAiSettings_Provider` và hai cột `Protected...ApiKey` của bản cũ nhưng không được dùng. Xem [AI-SETTINGS.vi.md](AI-SETTINGS.vi.md).
- Tài khoản sinh viên đã có `WeakQuestions` không xóa được, chỉ khóa được, để giữ lịch sử luyện tập.

Nullable đáng chú ý: CV/JD được chọn trong session, `ComparedCvId`, root/parent turn, answer/draft/code language, `CvEvidence`, `AiConsentProvider`, `FirstScore`/`LastScore`/`MasteredAt` của câu chưa luyện, các thời điểm chưa xảy ra, analysis JSON chưa gọi AI, token/chi phí chưa biết, và số đo giọng nói chưa thu thập. `null` nghĩa là chưa có/không đủ dữ liệu, không tương đương số 0.

Phân quyền không được thể hiện đầy đủ bằng sơ đồ: sinh viên xem dữ liệu mình; giảng viên xem sinh viên đang thuộc lớp mình sau khi sinh viên đồng ý tham gia, gồm tiến bộ và số liệu luyện điểm yếu nhưng không gồm nội dung `PracticeAttempts` hay `CvEvidence`; sinh viên đã bị mời khỏi lớp thì giảng viên chỉ còn xem báo cáo bài đã nộp, không có phần tiến bộ; admin quản lý hệ thống. SQL lưu timestamp bằng `datetimeoffset`; giao diện lớp/lịch sử hiển thị UTC+7.
