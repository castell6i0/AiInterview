using AiInterview.Domain.Entities;
using AiInterview.Infrastructure.Identity;
using AiInterview.Infrastructure.Persistence;
using AiInterview.Web.Helpers;
using AiInterview.Web.Services;
using AiInterview.Web.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AiInterview.Tests;

public sealed class WeakPracticeSchemaSqlTests
{
    private const string PreviousMigration = "20261113150244_AddClassBans";

    [Fact]
    public void InterviewKindKeepsOldValuesAndEveryKindHasALabel()
    {
        Assert.Equal(new[] { "Technical", "Behavioral", "Project", "JobDescription", "Mixed", "Coding", "Cv" }, Enum.GetNames<InterviewKind>());
        Assert.Equal(6, (int)InterviewKind.Cv);
        Assert.Equal("Theo CV", Ui.Label(InterviewKind.Cv));
        Assert.Equal("Theo CV", ClassroomUi.Label(InterviewKind.Cv));
        Assert.All(Enum.GetValues<InterviewKind>(), kind => Assert.NotEqual(kind.ToString(), Ui.Label(kind)));
    }

    [SqlFact]
    public async Task UpgradeBackfillsOnlyWeakGradedTurnsAndKeepsOldRows()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        Guid low, pass, ticked, skipped, followUp, ungraded, unfinished;
        await using (var db = sql.Context())
        {
            var done = await AddSession(db, owner.Id, SessionStatus.Completed, InterviewLanguage.English);
            low = AddTurn(db, done, 1, 4.99m).Id;
            pass = AddTurn(db, done, 2, 5m).Id;
            ticked = AddTurn(db, done, 3, 5m, needsPractice: true).Id;
            skipped = AddTurn(db, done, 4, 0m, status: TurnStatus.Skipped).Id;
            followUp = AddTurn(db, done, 5, 3m, depth: 1).Id;
            ungraded = AddTurn(db, done, 6, null, needsPractice: true).Id;
            var open = await AddSession(db, owner.Id, SessionStatus.ReadyForEvaluation, InterviewLanguage.Vietnamese);
            unfinished = AddTurn(db, open, 1, 2m).Id;
            db.UserAiSettings.Add(new UserAiSettings { UserId = owner.Id, UsePersonalSettings = true, Provider = "OpenAI", ProtectedOpenAiApiKey = "protected-sample", UpdatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }
        await using (var db = sql.Context())
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            await db.Database.MigrateAsync();
            await db.Database.MigrateAsync();
        }
        await using var verify = sql.Context();
        var saved = await verify.WeakQuestions.Include(x => x.SourceTurn!).ThenInclude(x => x.Session).ToListAsync();
        Assert.Equal(new[] { low, ticked, skipped, followUp, unfinished }.Order(), saved.Select(x => x.SourceTurnId!.Value).Order());
        Assert.All(saved, x =>
        {
            Assert.Equal(owner.Id, x.StudentId);
            Assert.Equal(x.SourceTurn!.Question, x.Question);
            Assert.Equal(x.SourceTurn.SkillTags, x.SkillTags);
            Assert.Equal(x.SourceTurn.CodeLanguage, x.CodeLanguage);
            Assert.Equal((x.SourceTurn.Session.PositionId, x.SourceTurn.Session.Level, x.SourceTurn.Session.Language, x.SourceTurn.Session.Kind, x.SourceTurn.Session.RubricVersionId),
                (x.PositionId, x.Level, x.Language, x.Kind, x.RubricVersionId));
            Assert.Equal(x.SourceTurn.SubmittedAt, x.CreatedAt);
            Assert.Null(x.QuestionBankId);
            Assert.Null(x.LastScore);
            Assert.Equal((0, WeakQuestionStatus.Practicing), (x.AttemptCount, x.Status));
        });
        Assert.Equal(4.99m, saved.Single(x => x.SourceTurnId == low).FirstScore);
        Assert.Equal(0m, saved.Single(x => x.SourceTurnId == skipped).FirstScore);
        var flagged = await verify.Turns.Where(x => x.NeedsPractice).Select(x => x.Id).ToListAsync();
        Assert.Equal(new[] { low, ticked, skipped, followUp, unfinished, ungraded }.Order(), flagged.Order());
        Assert.DoesNotContain(pass, flagged);
        Assert.Equal(7, await verify.Turns.CountAsync());
        Assert.Equal(6, await verify.TurnEvaluations.CountAsync());
        var settings = Assert.Single(await verify.UserAiSettings.ToListAsync());
        Assert.Equal((true, "OpenAI", "protected-sample"), (settings.UsePersonalSettings, settings.Provider, settings.ProtectedOpenAiApiKey));
        Assert.Null((await verify.Users.SingleAsync(x => x.Id == owner.Id)).AiConsentProvider);
    }

    [SqlFact]
    public async Task UpgradeTrimsLegacyOversizedQuestionsWithoutChangingTheSourceTurn()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        await using var db = sql.Context();
        var session = await AddSession(db, owner.Id, SessionStatus.Completed, InterviewLanguage.Vietnamese);
        var turn = AddTurn(db, session, 1, 2m);
        await db.SaveChangesAsync();
        await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        var legacy = string.Concat(Enumerable.Repeat("😀ế", 2_000));
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE [Turns] NOCHECK CONSTRAINT [CK_Turns_Question_Length]");
        await db.Database.ExecuteSqlAsync($"UPDATE [Turns] SET [Question] = {legacy}");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE [Turns] CHECK CONSTRAINT [CK_Turns_Question_Length]");

        await db.Database.MigrateAsync();

        await using var verify = sql.Context();
        Assert.Equal(legacy[..5_000], (await verify.WeakQuestions.SingleAsync()).Question);
        var source = await verify.Turns.SingleAsync(x => x.Id == turn.Id);
        Assert.Equal(legacy, source.Question);
        Assert.True(source.NeedsPractice);
    }

    [SqlFact]
    public async Task DowngradeRemovesOnlyNewDataAndCanUpgradeAgain()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        await using var db = sql.Context();
        var session = await AddSession(db, owner.Id, SessionStatus.Completed, InterviewLanguage.Vietnamese);
        AddTurn(db, session, 1, 2m);
        var shared = await db.Questions.CountAsync();
        var question = await AddClassQuestion(db, "Câu riêng của lớp", "Chủ đề riêng");
        var weak = Weak(session, owner.Id);
        weak.QuestionBankId = question.Id;
        weak.Attempts.Add(new PracticeAttempt { AttemptNumber = 1, Answer = "Trả lời", OverallScore = 6m });
        db.WeakQuestions.Add(weak);
        await db.SaveChangesAsync();

        await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        foreach (var table in new[] { "WeakQuestions", "PracticeAttempts" })
            Assert.Equal(0, await Scalar(db, $"SELECT COUNT(*) AS [Value] FROM sys.tables WHERE [name] = '{table}'"));
        Assert.Equal(0, await Scalar(db, "SELECT COUNT(*) AS [Value] FROM sys.columns WHERE [name] IN ('CvEvidence', 'UsesCvItems', 'SuggestedAnswer', 'AiConsentProvider', 'AiConsentAt') OR ([name] = 'ClassId' AND [object_id] = OBJECT_ID('Questions'))"));
        Assert.Equal(shared, await Scalar(db, "SELECT COUNT(*) AS [Value] FROM [Questions]"));
        Assert.Equal(1, await Scalar(db, "SELECT COUNT(*) AS [Value] FROM [Turns]"));
        Assert.Equal(1, await Scalar(db, "SELECT COUNT(*) AS [Value] FROM [Classes]"));

        await db.Database.MigrateAsync();

        await using var verify = sql.Context();
        Assert.Equal(1, await Scalar(verify, "SELECT COUNT(*) AS [Value] FROM sys.columns WHERE [name] = 'UsesCvItems' AND [object_id] = OBJECT_ID('Sessions')"));
        Assert.Equal(shared, await verify.Questions.CountAsync());
        Assert.Equal(2m, (await verify.WeakQuestions.SingleAsync()).FirstScore);
        Assert.Empty(await verify.PracticeAttempts.ToListAsync());
    }

    [SqlFact]
    public async Task DatabaseRejectsInvalidWeakQuestionsAttemptsAndOversizedText()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        var other = await sql.CreateStudentAsync();
        await using var db = sql.Context();
        var session = await AddSession(db, owner.Id, SessionStatus.Completed, InterviewLanguage.Vietnamese);
        var turn = AddTurn(db, session, 1, 2m);
        var spare = AddTurn(db, session, 2, 2m);
        await db.SaveChangesAsync();
        var question = await AddClassQuestion(db, "Câu riêng của lớp", "Chủ đề riêng");
        WeakQuestion FromTurn(Action<WeakQuestion>? change = null) { var weak = Weak(session, owner.Id); weak.SourceTurnId = turn.Id; change?.Invoke(weak); return weak; }
        WeakQuestion FromBank(string student) { var weak = Weak(session, student); weak.QuestionBankId = question.Id; return weak; }
        PracticeAttempt Attempt(int id, int number, decimal score) => new() { WeakQuestionId = id, AttemptNumber = number, Answer = "Trả lời", OverallScore = score };

        await Reject(db, Weak(session, owner.Id));
        await Reject(db, FromTurn(x => x.QuestionBankId = question.Id));
        await Reject(db, FromTurn(x => x.FirstScore = -0.01m));
        await Reject(db, FromTurn(x => x.FirstScore = 10.01m));
        await Reject(db, FromTurn(x => x.LastScore = -0.01m));
        await Reject(db, FromTurn(x => x.LastScore = 10.01m));
        await Reject(db, FromTurn(x => x.AttemptCount = -1));
        await Reject(db, FromTurn(x => x.Question = new string('x', 5_001)));
        await Reject(db, FromTurn(x => x.DraftAnswer = new string('x', 20_001)));

        var weak = FromTurn(x => { x.Question = new string('x', 5_000); x.FirstScore = 0m; x.LastScore = 10m; });
        db.AddRange(weak, FromBank(owner.Id), FromBank(other.Id));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await Reject(db, FromTurn());
        await Reject(db, FromBank(owner.Id));

        db.Add(Attempt(weak.Id, 1, 10m));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await Reject(db, Attempt(weak.Id, 1, 5m));
        await Reject(db, Attempt(weak.Id, 2, -0.01m));
        await Reject(db, Attempt(weak.Id, 2, 10.01m));
        await Reject(db, Attempt(weak.Id, 0, 5m));
        var oversized = Attempt(weak.Id, 2, 5m); oversized.Answer = new string('x', 20_001);
        await Reject(db, oversized);
        oversized = Attempt(weak.Id, 2, 5m); oversized.ResultJson = new string('x', 1_000_001);
        await Reject(db, oversized);

        await Assert.ThrowsAnyAsync<Exception>(() => db.Questions.Where(x => x.Id == question.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.SuggestedAnswer, new string('x', 5_001))));
        await Assert.ThrowsAnyAsync<Exception>(() => db.Turns.Where(x => x.Id == spare.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.CvEvidence, new string('x', 1_001))));
        Assert.Equal(1, await db.Turns.Where(x => x.Id == spare.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.CvEvidence, new string('x', 1_000))));
    }

    [SqlFact]
    public async Task AdminBankSeedAndDashboardNeverTouchClassQuestions()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        await using var scope = sql.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var admin = new AdminService(db, scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>());
        var seeded = await db.Questions.AsNoTracking().OrderBy(x => x.Id).FirstAsync();
        var shared = await db.Questions.CountAsync();
        var question = await AddClassQuestion(db, seeded.Content, "Testing", seeded);
        question.SuggestedAnswer = "Đáp án của lớp";
        var session = await AddSession(db, owner.Id, SessionStatus.Completed, seeded.Language, seeded.PositionId, seeded.Level);
        AddTurn(db, session, 1, 2m);
        db.Evaluations.Add(new Evaluation { SessionId = session.Id, OverallScore = 2m, ReadinessScore = 20, CompletionRate = 100m, Verdict = "No Hire" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        Assert.Equal(shared, (await admin.IndexAsync()).QuestionCount);
        var page = await admin.QuestionsAsync(null, null, 1);
        Assert.DoesNotContain(page.Questions, x => x.Id == question.Id);
        Assert.Null(await admin.QuestionAsync(question.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => admin.SaveQuestionAsync(new QuestionEditVm { Id = question.Id, PositionId = seeded.PositionId, Content = "Đổi", CompanyType = "Product" }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => admin.DeleteQuestionAsync(question.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => admin.SaveQuestionAsync(new QuestionEditVm { PositionId = seeded.PositionId, Content = "Mới", CompanyType = "Product", Kind = InterviewKind.Cv }));

        await DatabaseSeeder.SeedAsync(sql.Services, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Seed:Enabled"] = "true" }).Build(), development: false);
        db.ChangeTracker.Clear();
        Assert.Equal(shared + 1, await db.Questions.CountAsync());
        var kept = await db.Questions.Include(x => x.Tags).ThenInclude(x => x.Skill).SingleAsync(x => x.Id == question.Id);
        Assert.Equal((seeded.Content, "Đáp án của lớp", "Testing"), (kept.Content, kept.SuggestedAnswer, Assert.Single(kept.Tags).Skill.Name));

        var dashboard = await new DashboardService(db).IndexAsync(owner.Id, seeded.PositionId, seeded.Language, seeded.Level, default);
        Assert.Contains(dashboard.Skills, x => x.Skill == "Testing");
        Assert.DoesNotContain(dashboard.Recommendations, x => x.Id == question.Id);
    }

    [SqlFact]
    public async Task AdminCannotDeletePracticeOwnersAndOnlyDeactivatesPositionsUsedByClassQuestions()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        var consentOnly = await sql.CreateStudentAsync();
        await using var scope = sql.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var admin = new AdminService(db, scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>());
        var position = new Position { Name = "Vị trí chỉ có câu lớp" };
        db.Positions.Add(position);
        await db.SaveChangesAsync();
        var question = await AddClassQuestion(db, "Câu riêng của lớp", "Chủ đề riêng", new QuestionBank { PositionId = position.Id });
        db.WeakQuestions.Add(new WeakQuestion
        {
            StudentId = owner.Id, QuestionBankId = question.Id, PositionId = position.Id, Question = question.Content,
            RubricVersionId = await db.RubricVersions.Where(x => x.IsActive).Select(x => x.Id).SingleAsync()
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => admin.DeleteUserAsync(owner.Id, "admin"));
        Assert.Equal("Không xóa được vì sinh viên đã có dữ liệu luyện tập. Hãy khóa tài khoản thay vì xóa.", refused.Message);
        Assert.True(await db.Users.AnyAsync(x => x.Id == owner.Id));
        Assert.Equal(1, await db.WeakQuestions.CountAsync());
        await admin.DeleteUserAsync(consentOnly.Id, "admin");
        Assert.False(await db.Users.AnyAsync(x => x.Id == consentOnly.Id));
        await admin.DeletePositionAsync(position.Id);
        Assert.False((await db.Positions.AsNoTracking().SingleAsync(x => x.Id == position.Id)).IsActive);
    }

    private static async Task<InterviewSession> AddSession(AppDbContext db, string student, SessionStatus status, InterviewLanguage language,
        int? positionId = null, InterviewLevel level = InterviewLevel.Fresher)
    {
        var session = new InterviewSession
        {
            StudentId = student, Status = status, Language = language, Level = level, Kind = InterviewKind.Coding,
            PositionId = positionId ?? await db.Positions.OrderBy(x => x.Id).Select(x => x.Id).FirstAsync(),
            RubricVersionId = await db.RubricVersions.Where(x => x.IsActive).Select(x => x.Id).SingleAsync()
        };
        db.Sessions.Add(session);
        await db.SaveChangesAsync();
        return session;
    }

    private static InterviewTurn AddTurn(AppDbContext db, InterviewSession session, int number, decimal? score,
        bool needsPractice = false, TurnStatus status = TurnStatus.Answered, int depth = 0)
    {
        var turn = new InterviewTurn
        {
            SessionId = session.Id, SequenceNumber = number, MainQuestionNumber = number, FollowUpDepth = depth, Question = $"Câu {number}",
            SkillTags = "Testing", IsCoding = true, CodeLanguage = "csharp", Status = status, NeedsPractice = needsPractice,
            SubmittedAt = new DateTimeOffset(2026, 10, number, 1, 0, 0, TimeSpan.Zero),
            Evaluation = score is null ? null : new TurnEvaluation { OverallScore = score.Value }
        };
        db.Turns.Add(turn);
        return turn;
    }

    private static WeakQuestion Weak(InterviewSession session, string student) => new()
    {
        StudentId = student, PositionId = session.PositionId, RubricVersionId = session.RubricVersionId, Question = "Câu yếu"
    };

    private static async Task<QuestionBank> AddClassQuestion(AppDbContext db, string content, string skill, QuestionBank? like = null)
    {
        var lecturer = new ApplicationUser { UserName = $"{Guid.NewGuid():N}@example.test", FullName = "Giảng viên" };
        var question = new QuestionBank
        {
            Content = content, PositionId = like?.PositionId ?? await db.Positions.OrderBy(x => x.Id).Select(x => x.Id).FirstAsync(),
            Level = like?.Level ?? default, Language = like?.Language ?? default, Kind = like?.Kind ?? default,
            Class = new Classroom { LecturerId = lecturer.Id, Name = "Lớp kiểm thử", JoinCode = Guid.NewGuid().ToString("N")[..16] },
            Tags = [new QuestionSkillTag { Skill = await db.SkillTags.SingleOrDefaultAsync(x => x.Name == skill) ?? new SkillTag { Name = skill } }]
        };
        db.Users.Add(lecturer);
        db.Questions.Add(question);
        await db.SaveChangesAsync();
        return question;
    }

    private static Task<int> Scalar(AppDbContext db, string query) => db.Database.SqlQueryRaw<int>(query).SingleAsync();

    private static async Task Reject(AppDbContext db, object invalid)
    {
        db.Add(invalid);
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
    }
}
