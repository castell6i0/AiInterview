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
    public void PreviousIsTheLatestEarlierCompleteSessionOfTheSameFiveFactorContext()
    {
        var a = Plain(0);
        var provisional = Plain(10, s => { s.Evaluation!.IsProvisional = true; s.Evaluation.CompletionRate = 60; });
        var unfinished = new[] { Plain(12, s => s.Status = SessionStatus.ReadyForEvaluation), Plain(14, s => s.Evaluation = null), Plain(16, s => s.Evaluation!.CompletionRate = 80) };
        var c = Plain(20);
        var others = new[] { Plain(30, s => s.PositionId = 2), Plain(31, s => s.Level = InterviewLevel.Fresher), Plain(32, s => s.Language = InterviewLanguage.English),
            Plain(33, s => s.Kind = InterviewKind.Coding), Plain(34, s => s.RubricVersionId = 2) };
        var same = Plain(40, s => { s.PlannedQuestionCount = 7; s.Persona = InterviewPersona.Strict; s.Mode = InterviewMode.Voice; });

        var previous = ProgressService.Previous([same, .. others, c, .. unfinished, provisional, a]);

        Assert.Same(a, previous[c.Id]);
        Assert.Same(c, previous[same.Id]);
        Assert.Equal(2, previous.Count);
        Assert.Equal(6, new[] { c }.Concat(others).Select(ProgressContext.Of).Distinct().Count());
    }

    [Fact]
    public void PreviousOrdersByEndedAtThenCreatedAtThenId()
    {
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() }.Order().ToArray();
        var first = Plain(0, s => { s.CreatedAt = Start.AddHours(-5); s.EndedAt = Start.AddHours(-4); });
        var second = Plain(0, s => { s.CreatedAt = Start.AddHours(-3); s.EndedAt = null; });
        var third = Plain(0, s => { s.CreatedAt = Start.AddHours(-6); s.EndedAt = Start.AddHours(-2); });
        var low = Plain(0, s => { s.Id = ids[0]; s.EndedAt = Start.AddHours(-1); });
        var high = Plain(0, s => { s.Id = ids[1]; s.EndedAt = Start.AddHours(-1); });

        var previous = ProgressService.Previous([high, third, low, first, second]);

        Assert.Same(first, previous[second.Id]);
        Assert.Same(second, previous[third.Id]);
        Assert.Same(third, previous[low.Id]);
        Assert.Same(low, previous[high.Id]);
        Assert.Same(high, ProgressService.Ordered([low, third, high, first, second]).Last());
    }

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
    public async Task ReportProgressComparesWithThePreviousCompleteSessionAndPracticeOnlyChangesWeakStats()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        Guid a, b, c, coding;
        int retake;
        await using (var db = sql.Context())
        {
            (a, b, c, retake) = await SeedProgress(db, owner.Id);
            var first = await db.Turns.SingleAsync(t => t.SessionId == a && t.SequenceNumber == 1);
            var old = Weak(await db.Sessions.SingleAsync(s => s.Id == a), first, 5m);
            old.AttemptCount = 2;
            db.WeakQuestions.Add(old);
            coding = (await Scored(db, owner.Id, 9m, 60, kind: InterviewKind.Coding, turns: [(1, "SQL", 9m), (2, "SQL", 9m), (3, "SQL", 9m), (4, "SQL", 9m), (5, "SQL", 9m)])).Id;
            var running = await Scored(db, owner.Id, 0m, 70, turns: [(1, "SQL", 9m)]);
            await db.Sessions.Where(s => s.Id == running.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, SessionStatus.InProgress));
            await db.Evaluations.Where(e => e.SessionId == running.Id).ExecuteDeleteAsync();
            await db.SaveChangesAsync();
        }

        var report = await ReportFor(sql, owner.Id, c);
        var progress = report.Progress!;
        Assert.Equal(a, progress.Previous!.Id);
        Assert.Equal((5.20m, 6.75m), (progress.Previous.Evaluation!.OverallScore, progress.Session.Evaluation!.OverallScore));
        Assert.Equal(new decimal?[] { 5.40m, 5.65m, 5.90m, 6.15m, 6.40m }, progress.Criteria.Select(x => x.Before));
        Assert.Equal(new decimal?[] { 6.10m, 6.33m, 6.55m, 6.78m, 7.00m }, progress.Criteria.Select(x => x.Now));
        await using (var db = sql.Context())
        {
            var full = await db.Sessions.AsNoTracking().Include(s => s.RubricVersion).ThenInclude(r => r.Criteria).Include(s => s.Turns).ThenInclude(t => t.Evaluation).ThenInclude(e => e!.Scores).AsSplitQuery().SingleAsync(s => s.Id == c);
            var criteria = full.RubricVersion.Criteria.OrderBy(x => x.Id).ToArray();
            Assert.Equal(criteria.Select(x => x.Name), progress.Criteria.Select(x => x.Name));
            Assert.Equal(criteria.Select(AiInterview.Web.Helpers.Ui.Axis), progress.Axes);
        }
        Assert.Equal(new[] { new ProgressScore("Docker", null, 6m), new ProgressScore("Git", 5m, null), new ProgressScore("SQL", 5.4m, 7m) }, progress.Topics);
        Assert.Equal(new WeakStats(5, 4, 1, 5), report.Weak);

        var firstReport = await ReportFor(sql, owner.Id, a);
        Assert.False(firstReport.Progress!.Provisional);
        Assert.Null(firstReport.Progress.Previous);
        Assert.Empty(firstReport.Progress.Criteria);
        Assert.Equal(new WeakStats(5, 4, 1, 5), firstReport.Weak);
        var provisionalReport = await ReportFor(sql, owner.Id, b);
        Assert.True(provisionalReport.Progress!.Provisional);
        Assert.Null(provisionalReport.Progress.Previous);
        Assert.Null((await ReportFor(sql, owner.Id, coding)).Progress!.Previous);

        await using (var db = sql.Context())
        {
            var dashboard = await new DashboardService(db).IndexAsync(owner.Id, null, null, null, Ct);
            var points = dashboard.Progress.ToDictionary(p => p.Id);
            Assert.Equal(new[] { a, c, coding }.Order(), points.Keys.Order());
            Assert.Equal(points[a].Context, points[c].Context);
            Assert.NotEqual(points[a].Context, points[coding].Context);
            Assert.NotEqual(points[a].Position, points[coding].Position);
        }

        var before = ProgressJson(progress);
        string reports;
        await using (var db = sql.Context()) reports = JsonSerializer.Serialize(await db.Evaluations.OrderBy(e => e.SessionId).Select(e => new { e.SessionId, e.OverallScore }).ToListAsync());
        await using (var db = sql.Context())
        {
            var ai = new GradingAi(_ => 9m);
            Assert.Equal(1, await Practice(db, ai).SubmitAsync(owner.Id, retake, 1, "Câu trả lời luyện lại có ví dụ cụ thể.", Ct));
        }
        Assert.Equal(new WeakStats(5, 4, 1, 6), (await ReportFor(sql, owner.Id, c)).Weak);
        await using (var db = sql.Context())
            Assert.Equal(2, await Practice(db, new GradingAi(_ => 9m)).SubmitAsync(owner.Id, retake, 2, "Câu tương tự trả lời bằng một ví dụ khác.", Ct));
        var after = await ReportFor(sql, owner.Id, c);
        Assert.Equal(before, ProgressJson(after.Progress!));
        Assert.Equal(new WeakStats(5, 3, 2, 7), after.Weak);
        await using (var db = sql.Context())
            Assert.Equal(reports, JsonSerializer.Serialize(await db.Evaluations.OrderBy(e => e.SessionId).Select(e => new { e.SessionId, e.OverallScore }).ToListAsync()));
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
        Guid a, c, submitted;
        await using (var db = sql.Context())
        {
            var (classroom, assignment) = await ClassroomSqlIntegrationTests.CreateClassAndAssignment(db, lecturer.Id, student.Id);
            classId = classroom.Id;
            await new LecturerService(db).CreateAsync(otherLecturer.Id, "Lớp khác");
            (a, _, c, _) = await SeedProgress(db, student.Id);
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
            await new ClassroomService(db).SubmitAsync(assignment.Id, submitted, leaver.Id);
            await new LecturerService(db).KickAsync(classId, leaver.Id, lecturer.Id);
            await new LecturerService(db).SetActiveAsync(classId, lecturer.Id, false);
        }

        var own = await ReportFor(sql, student.Id, c);
        var seen = await ReportFor(sql, lecturer.Id, c, Roles.Lecturer);
        Assert.Equal("Dự án InterviewLab", own.Session.Turns.Single(t => t.SequenceNumber == 1).CvEvidence);
        Assert.Equal(ProgressJson(own.Progress!), ProgressJson(seen.Progress!));
        Assert.Equal(a, seen.Progress!.Previous!.Id);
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
            Assert.Equal(a, Assert.Single(page.Previous).Value.Id);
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
        Assert.NotNull(leaverOwn.Progress!.Previous);
        Assert.Equal(new WeakStats(1, 1, 0, 0), leaverOwn.Weak);
    }

    private static InterviewSession Plain(int minutes, Action<InterviewSession>? change = null)
    {
        var session = new InterviewSession
        {
            StudentId = "student", PositionId = 1, Level = InterviewLevel.Intern, Language = InterviewLanguage.Vietnamese, Kind = InterviewKind.Technical, RubricVersionId = 1,
            Status = SessionStatus.Completed, CreatedAt = Start.AddMinutes(minutes - 30), EndedAt = Start.AddMinutes(minutes),
            Evaluation = new Evaluation { OverallScore = 5m, CompletionRate = 100 }
        };
        change?.Invoke(session);
        return session;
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
        Guid earlier;
        var ids = new Dictionary<SessionStatus, Guid>();
        await using (var db = sql.Context())
        {
            earlier = (await Scored(db, owner.Id, 5.2m, 10, turns: [(1, "SQL", 5m), (2, "SQL", 5m), (3, "SQL", 5m), (4, "SQL", 5m), (5, "SQL", 5m)])).Id;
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
            Assert.Equal(status == SessionStatus.ReadyForEvaluation ? (false, (Guid?)earlier) : (true, null), (report.Progress!.Provisional, report.Progress.Previous?.Id));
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
        model.Session.Id, Previous = model.Previous?.Id, model.Provisional, model.Criteria, model.Topics, model.Axes,
        Now = model.Session.Evaluation?.OverallScore, Before = model.Previous?.Evaluation?.OverallScore
    });
}
