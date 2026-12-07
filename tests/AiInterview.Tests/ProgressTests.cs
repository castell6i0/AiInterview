using System.Reflection;
using System.Text.Json;
using AiInterview.Domain.Entities;
using AiInterview.Infrastructure.Identity;
using AiInterview.Infrastructure.Persistence;
using AiInterview.Web.Controllers;
using AiInterview.Web.Services;
using AiInterview.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AiInterview.Tests;

public sealed partial class WeakPracticeTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 12, 7, 20, 0, TimeSpan.Zero);

    [Fact]
    public void CriteriaUseTheRadarFormulaRoundedToTwoDecimals()
    {
        var criteria = new[] { new RubricCriterion { Id = 1, Code = "accuracy" }, new RubricCriterion { Id = 2, Code = "custom", Name = "Riêng" } };
        InterviewTurn Turn(int main, params decimal[] scores) => new()
        {
            MainQuestionNumber = main,
            Evaluation = scores.Length == 0 ? null : new TurnEvaluation { Scores = scores.Select((score, i) => new TurnScore { RubricCriterionId = i + 1, Score = score }).ToList() }
        };
        var session = new InterviewSession { PlannedQuestionCount = 3, Turns = [Turn(1, 6m, 5m), Turn(1, 8m), Turn(2, 5m, 7m), Turn(3)] };

        Assert.Equal(new[] { 4.00m, 3.17m }, ProgressService.Criteria(session, criteria));
        var midpoint = new InterviewSession { PlannedQuestionCount = 2, Turns = [Turn(1, 1.01m, 0.01m), Turn(2, 0m, 0m)] };
        Assert.Equal(new[] { 0.51m, 0.01m }, ProgressService.Criteria(midpoint, criteria));
        Assert.Equal(new[] { "Độ đúng", "Riêng" }, criteria.Select(AiInterview.Web.Helpers.Ui.Axis));
    }

    [Fact]
    public void ReportsAndStudentPagesStillRequireSignIn()
    {
        Assert.NotNull(typeof(InterviewsController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.Null(typeof(InterviewsController).GetMethod(nameof(InterviewsController.Report))!.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Equal(Roles.Lecturer, typeof(LecturerController).GetCustomAttribute<AuthorizeAttribute>()!.Roles);
    }

    [SqlFact]
    public async Task ReportProgressComparesTheSessionWithItsPracticeRoundOnTheSameQuestionsOnly()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        var stranger = await sql.CreateStudentAsync();
        Guid a, c;
        int[] weak;
        await using (var db = sql.Context())
        {
            (a, _, c, _) = await SeedProgress(db, owner.Id);
            weak = await db.WeakQuestions.Where(w => w.SourceTurn!.SessionId == c).OrderBy(w => w.SourceTurn!.SequenceNumber).Select(w => w.Id).ToArrayAsync();
        }
        async Task<string> Reports()
        {
            await using var db = sql.Context();
            return JsonSerializer.Serialize(await db.Evaluations.OrderBy(e => e.SessionId).Select(e => new { e.SessionId, e.OverallScore }).ToListAsync());
        }
        async Task Submit(int id, decimal score, string answer, int? round)
        {
            await using var db = sql.Context();
            var attempt = await db.WeakQuestions.Where(w => w.Id == id).Select(w => w.AttemptCount + 1).SingleAsync();
            Assert.Equal(attempt, await Practice(db, new GradingAi(_ => score)).SubmitAsync(owner.Id, id, attempt, answer, round, Ct));
        }
        async Task<(int Round, int Question)> Start()
        {
            await using var db = sql.Context();
            var ai = new GradingAi(_ => 1m);
            var result = Assert.IsType<RedirectToActionResult>(await Controller(new PracticeController(Practice(db, ai), new AiConsentService(db, ai)), owner.Id).Round(c, Ct));
            Assert.Equal("Question", result.ActionName);
            return ((int)result.RouteValues!["round"]!, (int)result.RouteValues["id"]!);
        }
        var reports = await Reports();

        var empty = (await ReportFor(sql, owner.Id, c)).Progress!;
        Assert.Null(empty.Round);
        Assert.Equal(weak, empty.Rows.Select(r => r.Question.Id));
        Assert.Null(empty.Before);
        Assert.Empty((await ReportFor(sql, owner.Id, a)).Progress!.Rows);

        await Submit(weak[0], 1m, "Luyện lẻ trước buổi luyện.", null);
        var (round, first) = await Start();
        Assert.Equal(weak[0], first);
        await Submit(weak[0], 6m, "Trả lời lại có ví dụ.", round);
        await Submit(weak[1], 2m, "Trả lời lại còn thiếu.", round);
        Assert.Equal((round, weak[2]), await Start());
        await using (var db = sql.Context())
        {
            var page = await Practice(db, new GradingAi(_ => 1m)).QuestionAsync(owner.Id, weak[2], null, ["Docker"], round, Ct);
            Assert.Equal((weak[3], 3, 4, 2), (page.NextId, page.Round!.Number, page.Round.Count, page.Round.Done));
            Assert.Empty(page.Topics);
        }
        await Submit(weak[2], 9m, "Câu đã vững vẫn luyện lại.", round);
        await Submit(weak[3], 9m, "Đạt câu gốc.", round);
        await Submit(weak[3], 8m, "Trả lời câu tương tự.", round);
        await Submit(weak[0], 1m, "Luyện lẻ sau buổi luyện.", null);

        var progress = (await ReportFor(sql, owner.Id, c)).Progress!;
        Assert.Equal(round, progress.Round!.Id);
        Assert.Equal(new decimal?[] { 6m, 2m, 9m, 9m }, progress.Rows.Select(r => r.Practice?.OverallScore));
        Assert.Equal(new decimal?[] { null, null, null, 8m }, progress.Rows.Select(r => r.Variant?.OverallScore));
        Assert.NotNull(progress.Rows[3].Variant!.VariantQuestion);
        Assert.Equal((4, 3.00m, 6.50m), (progress.Done, progress.Before, progress.Now));

        int late;
        await using (var db = sql.Context())
        {
            var session = await db.Sessions.Include(s => s.Turns).SingleAsync(s => s.Id == c);
            var added = Weak(session, session.Turns.Single(t => t.SequenceNumber == 5), 7m);
            db.WeakQuestions.Add(added);
            await db.SaveChangesAsync();
            late = added.Id;
        }
        var (second, opened) = await Start();
        Assert.NotEqual(round, second);
        Assert.Equal(weak[0], opened);
        var latest = (await ReportFor(sql, owner.Id, c)).Progress!;
        Assert.Equal((second, 0, 5), (latest.Round!.Id, latest.Done, latest.Rows.Count));
        Assert.Null(latest.Now);

        await using (var db = sql.Context())
        {
            var ai = new GradingAi(_ => 1m);
            InterviewsController Page(string user) => Controller(new InterviewsController(Interviews(db, ai), db, ai, new AiConsentService(db, ai)), user);
            var view = Assert.IsType<ProgressModel>(Assert.IsType<ViewResult>(await Page(owner.Id).Compare(c, round, Ct)).Model);
            Assert.Equal(weak, view.Rows.Select(r => r.Question.Id));
            Assert.Equal((3.00m, 6.50m), (view.Before, view.Now));
            Assert.Equal(new[] { second, round }, view.Rounds.Select(r => r.Id));
            Assert.IsType<NotFoundResult>(await Page(stranger.Id).Compare(c, round, Ct));
            Assert.IsType<NotFoundResult>(await Page(owner.Id).Compare(a, round, Ct));

            var practice = Controller(new PracticeController(Practice(db, ai), new AiConsentService(db, ai)), owner.Id);
            Assert.IsType<NotFoundResult>(await practice.Question(late, null, null, round, Ct));
            Assert.IsType<NotFoundResult>(await practice.Submit(late, 1, "Không thuộc buổi luyện này.", null, round, Ct));
            Assert.IsType<NotFoundResult>(await practice.Round(a, Ct));
            var foreign = Controller(new PracticeController(Practice(db, ai), new AiConsentService(db, ai)), stranger.Id);
            Assert.IsType<NotFoundResult>(await foreign.Round(c, Ct));
            Assert.IsType<NotFoundResult>(await foreign.Question(weak[0], null, null, round, Ct));
            Assert.Empty(ai.Requests);

            var index = await Practice(db, ai).IndexAsync(owner.Id, 1, 1, 1, true, Ct);
            var row = Assert.Single(index.Sessions);
            Assert.Equal((c, 5, 2, 2, second, 0, 5, true), (row.Id, row.Count, row.Mastered, row.Rounds, row.Round!.Id, row.Round.Done, row.Round.Count, row.Round.Open));
            Assert.Empty((await Practice(db, ai).IndexAsync(owner.Id, 1, 1, 1, false, Ct)).Sessions);
            Assert.Empty((await Practice(db, ai).IndexAsync(stranger.Id, 1, 1, 1, true, Ct)).Sessions);
        }
        Assert.Equal(reports, await Reports());
    }

    [SqlFact]
    public async Task LecturerSeesMemberProgressOnlyWhileTheStudentIsInTheClass()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var lecturer = await ClassroomSqlIntegrationTests.CreateLecturer(sql);
        var otherLecturer = await ClassroomSqlIntegrationTests.CreateLecturer(sql);
        var student = await sql.CreateStudentAsync();
        var stranger = await sql.CreateStudentAsync();
        var leaver = await sql.CreateStudentAsync();
        int classId;
        Guid c, submitted;
        int round;
        await using (var db = sql.Context())
        {
            var (classroom, assignment) = await ClassroomSqlIntegrationTests.CreateClassAndAssignment(db, lecturer.Id, student.Id);
            classId = classroom.Id;
            await new LecturerService(db).CreateAsync(otherLecturer.Id, "Lớp khác");
            (_, _, c, _) = await SeedProgress(db, student.Id);
            await db.Turns.Where(t => t.SessionId == c && t.SequenceNumber == 1).ExecuteUpdateAsync(s => s.SetProperty(t => t.CvEvidence, "Dự án InterviewLab"));
            await new ClassroomService(db).JoinAsync(leaver.Id, new JoinClassVm { Code = classroom.JoinCode, AcceptSharing = true });
            var earlier = ClassroomSqlIntegrationTests.Completed(leaver.Id, assignment);
            earlier.CreatedAt = DateTimeOffset.UtcNow.AddDays(-1);
            earlier.EndedAt = earlier.CreatedAt;
            var session = ClassroomSqlIntegrationTests.Completed(leaver.Id, assignment);
            db.Sessions.AddRange(earlier, session);
            await db.SaveChangesAsync();
            db.WeakQuestions.Add(Weak(session, session.Turns[0], 4m));
            await db.SaveChangesAsync();
            submitted = session.Id;
            var retried = await db.WeakQuestions.SingleAsync(w => w.SourceTurn!.SessionId == c && w.SourceTurn.SequenceNumber == 1);
            var practiced = new PracticeRound { SessionId = c, Attempts = [new PracticeAttempt { WeakQuestionId = retried.Id, AttemptNumber = 2, Answer = "Luyện lại.", OverallScore = 6m, Model = "test" }] };
            db.PracticeRounds.Add(practiced);
            await db.SaveChangesAsync();
            round = practiced.Id;
            await new ClassroomService(db).SubmitAsync(assignment.Id, submitted, leaver.Id);
            await new LecturerService(db).KickAsync(classId, leaver.Id, lecturer.Id);
            await new LecturerService(db).SetActiveAsync(classId, lecturer.Id, false);
        }

        var own = await ReportFor(sql, student.Id, c);
        var seen = await ReportFor(sql, lecturer.Id, c, Roles.Lecturer);
        Assert.Equal("Dự án InterviewLab", own.Session.Turns.Single(t => t.SequenceNumber == 1).CvEvidence);
        Assert.Equal(ProgressJson(own.Progress!), ProgressJson(seen.Progress!));
        Assert.Equal((round, 6m), (seen.Progress!.Round!.Id, seen.Progress.Rows[0].Practice!.OverallScore));
        Assert.Equal(new WeakStats(4, 3, 1, 3), seen.Weak);
        Assert.NotEmpty(own.WeakQuestions);
        Assert.Empty(seen.WeakQuestions);
        Assert.All(seen.Session.Turns, t => Assert.Null(t.CvEvidence));

        await using (var db = sql.Context())
        {
            var page = (await new LecturerService(db).StudentAsync(classId, student.Id, lecturer.Id))!;
            Assert.Equal(c, page.Latest!.Session.Id);
            Assert.Equal(ProgressJson(own.Progress!), ProgressJson(page.Latest));
            Assert.Equal(new WeakStats(4, 3, 1, 3), page.Weak);
            Assert.Null(await new LecturerService(db).StudentAsync(classId, student.Id, otherLecturer.Id));
            Assert.Null(await new LecturerService(db).StudentAsync(classId, leaver.Id, lecturer.Id));
        }
        Assert.IsType<NotFoundResult>(await ReportResult(sql, otherLecturer.Id, c, Roles.Lecturer));
        Assert.IsType<NotFoundResult>(await ReportResult(sql, stranger.Id, c));

        var left = await ReportFor(sql, lecturer.Id, submitted, Roles.Lecturer);
        Assert.Equal(submitted, left.Session.Id);
        Assert.Null(left.Progress);
        Assert.Null(left.Weak);
        var leaverOwn = await ReportFor(sql, leaver.Id, submitted);
        Assert.Null(leaverOwn.Progress!.Round);
        Assert.Single(leaverOwn.Progress.Rows);
        Assert.Equal(new WeakStats(1, 1, 0, 0), leaverOwn.Weak);
    }

    private static async Task<(Guid A, Guid B, Guid C, int Retake)> SeedProgress(AppDbContext db, string student)
    {
        var a = await Scored(db, student, 5.20m, 0, turns: [(1, "SQL,Git", 5m), (2, "SQL", 6m), (3, "SQL", 5m), (4, "SQL", 6m), (5, "SQL", 5m)]);
        var b = await Scored(db, student, 9m, 10, complete: false, turns: [(1, "SQL", 9m)]);
        var c = await Scored(db, student, 6.75m, 20, turns: [(1, "SQL", 7m), (1, "Testing", null), (2, "Docker", 8m), (2, "Docker", 4m), (3, "SQL", 7m), (4, "SQL", 7m), (5, "SQL", 7m)]);
        var weak = c.Turns.Take(4).Select(turn => Weak(c, turn, 3m)).ToArray();
        weak[0].AttemptCount = weak[1].AttemptCount = weak[2].AttemptCount = 1;
        weak[2].Status = WeakQuestionStatus.Mastered;
        db.WeakQuestions.AddRange(weak);
        await db.SaveChangesAsync();
        return (a.Id, b.Id, c.Id, weak[3].Id);
    }

    [SqlFact]
    public async Task ReportAndLecturerPageShowTheSameStudentWideWeakStatsAcrossSessions()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var lecturer = await ClassroomSqlIntegrationTests.CreateLecturer(sql);
        var student = await sql.CreateStudentAsync();
        var other = await sql.CreateStudentAsync();
        int classId;
        Guid a, b, c;
        await using (var db = sql.Context())
        {
            classId = (await ClassroomSqlIntegrationTests.CreateClassAndAssignment(db, lecturer.Id, student.Id)).Class.Id;
            (a, b, c, _) = await SeedProgress(db, student.Id);
            var sessions = await db.Sessions.Include(s => s.Turns).Where(s => s.Id == a || s.Id == b).ToDictionaryAsync(s => s.Id);
            var inA = Weak(sessions[a], sessions[a].Turns.Single(t => t.SequenceNumber == 1), 4m);
            inA.AttemptCount = 2;
            var inB = Weak(sessions[b], sessions[b].Turns.Single(), 4m);
            inB.AttemptCount = 1;
            inB.Status = WeakQuestionStatus.Mastered;
            var elsewhere = await Scored(db, other.Id, 3m, 5, turns: [(1, "SQL", 3m)]);
            db.WeakQuestions.AddRange(inA, inB, Weak(elsewhere, elsewhere.Turns[0], 3m));
            await db.SaveChangesAsync();
        }

        var expected = new WeakStats(6, 4, 2, 6);
        await using (var db = sql.Context())
            Assert.Equal(expected, (await new LecturerService(db).StudentAsync(classId, student.Id, lecturer.Id))!.Weak);
        foreach (var id in new[] { a, b, c })
        {
            Assert.Equal(expected, (await ReportFor(sql, student.Id, id)).Weak);
            Assert.Equal(expected, (await ReportFor(sql, lecturer.Id, id, Roles.Lecturer)).Weak);
        }
    }

    [SqlFact]
    public async Task StudentMovedToLecturerKeepsOldDataButLosesStudentPages()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        var weak = await AddWeak(sql, owner.Id);
        await using (var db = sql.Context())
        {
            db.PracticeAttempts.Add(new PracticeAttempt { WeakQuestionId = weak, AttemptNumber = 1, Answer = "Trả lời luyện.", OverallScore = 6m, Model = "test" });
            db.CvProfiles.Add(new CvProfile { StudentId = owner.Id, FileName = "cv.pdf", ExtractedText = "Dự án C#" });
            await db.SaveChangesAsync();
        }
        async Task<string> Data()
        {
            await using var db = sql.Context();
            return JsonSerializer.Serialize(new
            {
                Sessions = await db.Sessions.Where(s => s.StudentId == owner.Id).Select(s => new { s.Id, s.Status, Turns = s.Turns.Count }).ToListAsync(),
                Weak = await db.WeakQuestions.Where(w => w.StudentId == owner.Id).Select(w => new { w.Id, w.Status, w.AttemptCount, w.SourceTurnId }).ToListAsync(),
                Attempts = await db.PracticeAttempts.Select(a => new { a.Id, a.Answer, a.OverallScore }).ToListAsync(),
                Cv = await db.CvProfiles.Where(c => c.StudentId == owner.Id).Select(c => new { c.Id, c.FileName }).ToListAsync()
            });
        }
        var before = await Data();

        await using (var scope = sql.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var stamp = (await users.FindByIdAsync(owner.Id))!.SecurityStamp;
            await new AdminService(scope.ServiceProvider.GetRequiredService<AppDbContext>(), users).UpdateUserAsync(new UserAccessVm { UserId = owner.Id, Role = Roles.Lecturer }, "another-admin");
            var user = (await users.FindByIdAsync(owner.Id))!;
            Assert.Equal(Roles.Lecturer, Assert.Single(await users.GetRolesAsync(user)));
            Assert.NotEqual(stamp, user.SecurityStamp);
        }

        Assert.Equal(before, await Data());
        Assert.Contains("\"Attempts\":[{", before);
        Assert.Equal(Roles.Student, typeof(PracticeController).GetCustomAttribute<AuthorizeAttribute>()!.Roles);
        Assert.All(typeof(InterviewsController).GetMethods().Where(m => m.Name == nameof(InterviewsController.Cv)),
            m => Assert.Equal(Roles.Student, m.GetCustomAttribute<AuthorizeAttribute>()!.Roles));
    }

    [SqlFact]
    public async Task OldOpenSessionsInEveryStateReachTheReportKeepOldAnswersAndOnlyTheFullOneIsCompared()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        var ids = new Dictionary<SessionStatus, Guid>();
        await using (var db = sql.Context())
        {
            await Scored(db, owner.Id, 5.2m, 10, turns: [(1, "SQL", 5m), (2, "SQL", 5m), (3, "SQL", 5m), (4, "SQL", 5m), (5, "SQL", 5m)]);
            var position = await db.Positions.Where(p => p.IsActive).OrderBy(p => p.Id).Select(p => p.Id).FirstAsync();
            var rubric = await db.RubricVersions.Where(r => r.IsActive).Select(r => r.Id).SingleAsync();
            foreach (var (status, answered, draft) in new[] { (SessionStatus.Created, 0, (string?)null), (SessionStatus.InProgress, 2, "Nháp cũ"), (SessionStatus.AwaitingQuestion, 2, null), (SessionStatus.ReadyForEvaluation, 5, null) })
            {
                var session = new InterviewSession
                {
                    StudentId = owner.Id, PositionId = position, RubricVersionId = rubric, Level = InterviewLevel.Intern, Language = InterviewLanguage.Vietnamese, Kind = InterviewKind.Technical,
                    PlannedQuestionCount = 5, Status = status, CvSnapshot = "CV cũ", CreatedAt = Start.AddMinutes(20), EndedAt = status == SessionStatus.ReadyForEvaluation ? Start.AddMinutes(30) : null,
                    Turns = Enumerable.Range(1, answered + (draft is null ? 0 : 1)).Select(i => new InterviewTurn
                    {
                        SequenceNumber = i, MainQuestionNumber = i, Question = $"Câu cũ {i} ({status})", SkillTags = "SQL", CreatedAt = Start,
                        Status = i > answered ? TurnStatus.Pending : TurnStatus.Answered, Answer = i > answered ? null : $"Trả lời cũ {i}.", DraftAnswer = i > answered ? draft : null, SubmittedAt = i > answered ? null : Start
                    }).ToList()
                };
                db.Sessions.Add(session);
                ids[status] = session.Id;
            }
            await db.SaveChangesAsync();
        }

        var ai = new GradingAi(_ => 7m);
        await using (var db = sql.Context())
        {
            var interviews = Interviews(db, ai);
            foreach (var status in new[] { SessionStatus.Created, SessionStatus.InProgress, SessionStatus.AwaitingQuestion })
            {
                var turn = (await interviews.GenerateNextAsync(owner.Id, ids[status], null, Ct))!;
                Assert.Equal(status == SessionStatus.InProgress ? "Nháp cũ" : null, turn.DraftAnswer);
                await interviews.AnswerAsync(owner.Id, ids[status], new SubmitAnswerModel { TurnId = turn.Id, Answer = "Trả lời sau nâng cấp." }, Ct);
                await interviews.EndAsync(owner.Id, ids[status], Ct);
            }
            foreach (var id in ids.Values) await interviews.EvaluateAsync(owner.Id, id, null, Ct);
        }

        Assert.Equal(2, ai.Requests.Count(r => r.Operation == "question"));
        await using (var verify = sql.Context())
        {
            var turns = await verify.Turns.Where(t => ids.Values.Contains(t.SessionId)).ToListAsync();
            var old = turns.Where(t => t.SubmittedAt == Start).ToList();
            Assert.Equal(9, old.Count);
            Assert.All(old, t => Assert.Equal(($"Trả lời cũ {t.SequenceNumber}.", TurnStatus.Answered), (t.Answer, t.Status)));
            Assert.Equal(3, turns.Count(t => t.Answer == "Trả lời sau nâng cấp."));
            Assert.All(await verify.Sessions.Where(s => ids.Values.Contains(s.Id)).ToListAsync(), s => Assert.Equal((SessionStatus.Completed, "CV cũ"), (s.Status, s.CvSnapshot)));
        }
        foreach (var (status, id) in ids)
        {
            var report = await ReportFor(sql, owner.Id, id);
            Assert.Null(report.Progress!.Round);
            Assert.NotNull(report.Weak);
        }
    }

    private static async Task<InterviewSession> Scored(AppDbContext db, string student, decimal overall, int minutes, bool complete = true,
        InterviewKind kind = InterviewKind.Technical, params (int Main, string Tags, decimal? Score)[] turns)
    {
        var rubric = await db.RubricVersions.Include(r => r.Criteria).SingleAsync(r => r.IsActive);
        var session = new InterviewSession
        {
            StudentId = student, PositionId = await db.Positions.Where(p => p.IsActive).OrderBy(p => p.Id).Select(p => p.Id).FirstAsync(), RubricVersionId = rubric.Id,
            Level = InterviewLevel.Intern, Language = InterviewLanguage.Vietnamese, Kind = kind, PlannedQuestionCount = 5, Status = SessionStatus.Completed,
            CreatedAt = Start.AddMinutes(minutes - 30), StartedAt = Start.AddMinutes(minutes - 30), EndedAt = Start.AddMinutes(minutes),
            Evaluation = new Evaluation { OverallScore = overall, ReadinessScore = 50, CompletionRate = complete ? 100 : 50, IsProvisional = !complete, Verdict = "Cần luyện thêm", Model = "progress-test" }
        };
        session.Turns = turns.Select((t, i) => new InterviewTurn
        {
            SequenceNumber = i + 1, MainQuestionNumber = t.Main, FollowUpDepth = turns.Take(i).Count(x => x.Main == t.Main), Question = $"Câu {i + 1}", SkillTags = t.Tags,
            Status = t.Score is null ? TurnStatus.Skipped : TurnStatus.Answered, Answer = t.Score is null ? "" : $"Trả lời {i + 1}.", SubmittedAt = session.EndedAt,
            Evaluation = t.Score is not decimal score ? null : new TurnEvaluation
            {
                OverallScore = score,
                Scores = rubric.Criteria.OrderBy(x => x.Id).Select((criterion, k) => new TurnScore { RubricCriterionId = criterion.Id, Score = score + k * 0.25m, Feedback = "Nhận xét.", Evidence = "" }).ToList()
            }
        }).ToList();
        db.Sessions.Add(session);
        await db.SaveChangesAsync();
        return session;
    }

    private static async Task<IActionResult> ReportResult(SqlIntegrationTests.SqlDatabase sql, string user, Guid id, string role = Roles.Student)
    {
        await using var db = sql.Context();
        var ai = new GradingAi(_ => 1m);
        return await Controller(new InterviewsController(Interviews(db, ai), db, ai, new AiConsentService(db, ai)), user, role).Report(id, Ct);
    }

    private static async Task<ReportModel> ReportFor(SqlIntegrationTests.SqlDatabase sql, string user, Guid id, string role = Roles.Student) =>
        Assert.IsType<ReportModel>(Assert.IsType<ViewResult>(await ReportResult(sql, user, id, role)).Model);

    private static string ProgressJson(ProgressModel model) => JsonSerializer.Serialize(new
    {
        model.Session.Id, Round = model.Round?.Id, model.Before, model.Now,
        Rows = model.Rows.Select(r => new { r.Question.Id, r.Question.FirstScore, Practice = r.Practice?.OverallScore, Variant = r.Variant?.OverallScore })
    });
}
