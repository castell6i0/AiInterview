using AiInterview.Application.DTOs;
using AiInterview.Domain.Entities;
using AiInterview.Web.Services;

namespace AiInterview.Web.ViewModels;

public sealed record PracticeRow(int Id, string Question, string Position, DateTimeOffset? SessionDate, int FollowUpDepth, string? ClassName,
    string SkillTags, decimal? FirstScore, decimal? LastScore, int AttemptCount, WeakQuestionStatus Status, bool HasDraft, bool HasVariant);

public sealed class PracticeIndexModel
{
    public int PracticingCount { get; set; }
    public int MasteredCount { get; set; }
    public int AttemptCount { get; set; }
    public int Page { get; set; }
    public int PageCount { get; set; }
    public int MasteredPage { get; set; }
    public int MasteredPageCount { get; set; }
    public int? NextId { get; set; }
    public List<PracticeRow> Practicing { get; set; } = [];
    public List<PracticeRow> Mastered { get; set; } = [];
    public AiAccessState Ai { get; set; } = null!;
}

public sealed record PracticeResultModel(PracticeAttempt Attempt, AnswerEvaluationResult Result, WeakQuestion Question, decimal? Before);

public sealed class PracticeQuestionModel
{
    public WeakQuestion Question { get; set; } = null!;
    public List<InterviewTurn> PreviousTurns { get; set; } = [];
    public List<PracticeResultModel> Results { get; set; } = [];
    public PracticeResultModel? Current { get; set; }
    public int? NextId { get; set; }
    public bool Busy { get; set; }
    public string Answer { get; set; } = "";
    public string? Error { get; set; }
    public int TimeoutSeconds { get; set; }
    public AiAccessState Ai { get; set; } = null!;
    public string[] Topics { get; set; } = [];
    public string? TopicQuery => Topics.Length == 0 ? null : string.Join(",", Topics);
}
