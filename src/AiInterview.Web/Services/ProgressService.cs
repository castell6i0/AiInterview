using System.Linq.Expressions;
using AiInterview.Domain.Entities;
using AiInterview.Infrastructure.Persistence;
using AiInterview.Web.Helpers;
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

    public static IEnumerable<InterviewSession> Ordered(IEnumerable<InterviewSession> sessions) =>
        sessions.Where(IsComplete).OrderBy(s => s.EndedAt ?? s.CreatedAt).ThenBy(s => s.Id);

    public static Dictionary<Guid, InterviewSession> Previous(IEnumerable<InterviewSession> sessions) =>
        Ordered(sessions).GroupBy(ProgressContext.Of).SelectMany(group =>
        {
            var ordered = group.ToArray();
            return ordered.Skip(1).Zip(ordered);
        }).ToDictionary(pair => pair.First.Id, pair => pair.Second);

    public static decimal[] Criteria(InterviewSession session, IEnumerable<RubricCriterion> criteria) => criteria.Select(c =>
        Math.Round(session.Turns.GroupBy(t => t.MainQuestionNumber).Sum(g => g.Average(t => t.Evaluation?.Scores.SingleOrDefault(x => x.RubricCriterionId == c.Id)?.Score ?? 0)) / session.PlannedQuestionCount, 2, MidpointRounding.AwayFromZero)).ToArray();

    public static async Task<ProgressModel> CompareAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var session = await Scored(db).SingleAsync(s => s.Id == id, ct);
        if (!IsComplete(session)) return new ProgressModel { Session = session, Provisional = true };
        var context = ProgressContext.Of(session);
        var candidates = await db.Sessions.AsNoTracking().Include(s => s.Evaluation).Where(Complete)
            .Where(s => s.StudentId == session.StudentId && s.PositionId == context.PositionId && s.Level == context.Level
                && s.Language == context.Language && s.Kind == context.Kind && s.RubricVersionId == context.RubricVersionId)
            .ToListAsync(ct);
        if (!Previous(candidates).TryGetValue(id, out var earlier)) return new ProgressModel { Session = session };
        var previous = await Scored(db).SingleAsync(s => s.Id == earlier.Id, ct);
        var criteria = session.RubricVersion.Criteria.OrderBy(c => c.Id).ToArray();
        var now = Criteria(session, criteria);
        var before = Criteria(previous, criteria);
        var nowTopics = DashboardService.CalculateSkills([session]).ToDictionary(x => x.Skill, x => x.Score, StringComparer.OrdinalIgnoreCase);
        var beforeTopics = DashboardService.CalculateSkills([previous]).ToDictionary(x => x.Skill, x => x.Score, StringComparer.OrdinalIgnoreCase);
        return new ProgressModel
        {
            Session = session, Previous = previous,
            Criteria = criteria.Select((c, i) => new ProgressScore(c.Name, before[i], now[i])).ToList(),
            Axes = criteria.Select(Ui.Axis).ToArray(),
            Topics = nowTopics.Keys.Concat(beforeTopics.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)
                .Select(topic => new ProgressScore(topic, beforeTopics.TryGetValue(topic, out var b) ? b : null, nowTopics.TryGetValue(topic, out var n) ? n : null)).ToList()
        };
    }

    public static async Task<WeakStats> WeakStatsAsync(AppDbContext db, string student, CancellationToken ct)
    {
        var rows = await db.WeakQuestions.Where(w => w.StudentId == student)
            .GroupBy(w => w.Status).Select(g => new { Status = g.Key, Count = g.Count(), Attempts = g.Sum(w => w.AttemptCount) }).ToListAsync(ct);
        return new WeakStats(rows.Sum(r => r.Count), rows.Where(r => r.Status == WeakQuestionStatus.Practicing).Sum(r => r.Count),
            rows.Where(r => r.Status == WeakQuestionStatus.Mastered).Sum(r => r.Count), rows.Sum(r => r.Attempts));
    }

    private static IQueryable<InterviewSession> Scored(AppDbContext db) => db.Sessions.AsNoTracking()
        .Include(s => s.Evaluation).Include(s => s.RubricVersion).ThenInclude(r => r.Criteria)
        .Include(s => s.Turns).ThenInclude(t => t.Evaluation).ThenInclude(e => e!.Scores).AsSplitQuery();
}
