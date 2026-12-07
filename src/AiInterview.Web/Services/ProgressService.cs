using System.Linq.Expressions;
using AiInterview.Domain.Entities;
using AiInterview.Infrastructure.Persistence;
using AiInterview.Web.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace AiInterview.Web.Services;

public readonly record struct ProgressContext(int PositionId, InterviewLevel Level, InterviewLanguage Language, InterviewKind Kind, int RubricVersionId)
{
    public static ProgressContext Of(InterviewSession session) =>
        new(session.PositionId, session.Level, session.Language, session.Kind, session.RubricVersionId);
}

public static class ProgressService
{
    public static readonly Expression<Func<InterviewSession, bool>> Complete = s =>
        s.Status == SessionStatus.Completed && s.Evaluation != null && !s.Evaluation.IsProvisional && s.Evaluation.CompletionRate == 100;
    public static readonly Func<InterviewSession, bool> IsComplete = Complete.Compile();

    public static decimal[] Criteria(InterviewSession session, IEnumerable<RubricCriterion> criteria) => criteria.Select(c =>
        Math.Round(session.Turns.GroupBy(t => t.MainQuestionNumber).Sum(g => g.Average(t => t.Evaluation?.Scores.SingleOrDefault(x => x.RubricCriterionId == c.Id)?.Score ?? 0)) / session.PlannedQuestionCount, 2, MidpointRounding.AwayFromZero)).ToArray();

    public static async Task<ProgressModel> CompareAsync(AppDbContext db, Guid id, int? roundId, CancellationToken ct)
    {
        var session = await db.Sessions.AsNoTracking().Include(s => s.Position).SingleAsync(s => s.Id == id, ct);
        var rounds = await db.PracticeRounds.AsNoTracking().Where(r => r.SessionId == id).OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).ToListAsync(ct);
        var round = roundId is null ? rounds.FirstOrDefault() : rounds.SingleOrDefault(r => r.Id == roundId) ?? throw new KeyNotFoundException("Không tìm thấy buổi luyện.");
        var questions = round is null ? db.WeakQuestions.AsNoTracking().Where(w => w.SourceTurn!.SessionId == id).OrderBy(w => w.SourceTurn!.SequenceNumber)
            : WeakPracticeService.RoundQuestions(db, round);
        var weak = await questions.Include(w => w.SourceTurn).ToListAsync(ct);
        var attempts = round is null ? [] : await db.PracticeAttempts.AsNoTracking().Where(a => a.PracticeRoundId == round.Id).OrderBy(a => a.AttemptNumber).ToListAsync(ct);
        return new ProgressModel
        {
            Session = session, Round = round, Rounds = rounds,
            Rows = weak.Select(w => new ProgressRow(w, attempts.LastOrDefault(a => a.WeakQuestionId == w.Id && a.VariantQuestion is null),
                attempts.LastOrDefault(a => a.WeakQuestionId == w.Id && a.VariantQuestion is not null))).ToList()
        };
    }

    public static async Task<WeakStats> WeakStatsAsync(AppDbContext db, string student, CancellationToken ct)
    {
        var rows = await db.WeakQuestions.Where(w => w.StudentId == student)
            .GroupBy(w => w.Status).Select(g => new { Status = g.Key, Count = g.Count(), Attempts = g.Sum(w => w.AttemptCount) }).ToListAsync(ct);
        return new WeakStats(rows.Sum(r => r.Count), rows.Where(r => r.Status == WeakQuestionStatus.Practicing).Sum(r => r.Count),
            rows.Where(r => r.Status == WeakQuestionStatus.Mastered).Sum(r => r.Count), rows.Sum(r => r.Attempts));
    }
}
