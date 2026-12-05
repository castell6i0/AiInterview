using System.ComponentModel.DataAnnotations;
using AiInterview.Application.DTOs;
using AiInterview.Application.Services;
using AiInterview.Domain.Entities;
using AiInterview.Web.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace AiInterview.Web.ViewModels;

public sealed class CreateInterviewModel
{
    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn vị trí.")]
    public int PositionId { get; set; }
    public int? JobDescriptionId { get; set; }
    public int? AssignmentId { get; set; }
    [EnumDataType(typeof(InterviewLevel))] public InterviewLevel Level { get; set; }
    [EnumDataType(typeof(InterviewLanguage))] public InterviewLanguage Language { get; set; }
    [EnumDataType(typeof(InterviewMode))] public InterviewMode Mode { get; set; }
    [EnumDataType(typeof(InterviewKind))] public InterviewKind Kind { get; set; }
    [EnumDataType(typeof(InterviewPersona))] public InterviewPersona Persona { get; set; }
    [Range(5, 10, ErrorMessage = "Chọn từ 5 đến 10 câu chính.")] public int QuestionCount { get; set; } = 5;
    [StringLength(500)] public string? FocusSkills { get; set; }
    public List<Position> Positions { get; set; } = [];
    public List<JobDescription> Jds { get; set; } = [];
    public string? AssignmentTitle { get; set; }
    [BindNever, ValidateNever] public AiAccessState Ai { get; set; } = null!;
}
public sealed class CvInterviewModel
{
    [Range(1, int.MaxValue, ErrorMessage = InterviewService.CvInvalid)] public int CvProfileId { get; set; }
    public int PositionId { get; set; }
    public int? AssignmentId { get; set; }
    [EnumDataType(typeof(InterviewLevel))] public InterviewLevel Level { get; set; }
    [EnumDataType(typeof(InterviewLanguage))] public InterviewLanguage Language { get; set; }
    [EnumDataType(typeof(InterviewMode))] public InterviewMode Mode { get; set; }
    [EnumDataType(typeof(InterviewPersona))] public InterviewPersona Persona { get; set; }
    [Range(5, 10, ErrorMessage = "Chọn từ 5 đến 10 câu chính.")] public int QuestionCount { get; set; } = 5;
    [BindNever, ValidateNever] public InterviewKind Kind { get; set; } = InterviewKind.Cv;
    [BindNever, ValidateNever] public string? AssignmentTitle { get; set; }
    [BindNever, ValidateNever] public List<Position> Positions { get; set; } = [];
    [BindNever, ValidateNever] public List<CvChoice> Cvs { get; set; } = [];
    [BindNever, ValidateNever] public int TimeoutSeconds { get; set; }
    [BindNever, ValidateNever] public AiAccessState Ai { get; set; } = null!;
}
public sealed record CvChoice(int Id, string FileName, DateTimeOffset CreatedAt, CvAnalysis? Analysis)
{
    public bool HasItems => QuestionPlanning.CvItems(Guid.Empty, Analysis).Length > 0;
    public string Source => Analysis is not { } a ? "Có sau khi phân tích" : $"{a.Projects.Length} dự án · {a.Experience.Length} kinh nghiệm · {a.Skills.Length} kỹ năng";
}
public sealed class SubmitAnswerModel
{
    public Guid TurnId { get; set; }
    [StringLength(20000, ErrorMessage = "Câu trả lời tối đa 20.000 ký tự.")]
    public string Answer { get; set; } = "";
    public bool Skip { get; set; }
    public SpeechTelemetry? Telemetry { get; set; }
}
public sealed class DraftAnswerModel
{
    public Guid TurnId { get; set; }
    [StringLength(20000)] public string Answer { get; set; } = "";
}
public sealed class MarkTurnModel
{
    public Guid TurnId { get; set; }
    public bool Starred { get; set; }
    public bool NeedsPractice { get; set; }
}
public sealed class RoomModel
{
    public InterviewSession Session { get; set; } = null!;
    public AiAccessState Ai { get; set; } = null!;
}
public sealed class ReportModel
{
    public InterviewSession Session { get; set; } = null!;
    public List<AiRequestLog> Usage { get; set; } = [];
    public List<LecturerComment> Comments { get; set; } = [];
    public Dictionary<Guid, WeakQuestion> WeakQuestions { get; set; } = [];
    public ProgressModel? Progress { get; set; }
    public WeakStats? Weak { get; set; }
}
public sealed record ProgressScore(string Name, decimal? Before, decimal? Now);
public sealed record WeakStats(int Total, int Practicing, int Mastered, int Attempts);
public sealed class ProgressModel
{
    public InterviewSession Session { get; init; } = null!;
    public InterviewSession? Previous { get; init; }
    public bool Provisional { get; init; }
    public List<ProgressScore> Criteria { get; init; } = [];
    public string[] Axes { get; init; } = [];
    public List<ProgressScore> Topics { get; init; } = [];
}
public sealed class CompareModel
{
    public InterviewSession Left { get; set; } = null!;
    public InterviewSession Right { get; set; } = null!;
}
