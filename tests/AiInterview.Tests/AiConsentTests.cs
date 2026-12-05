using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using AiInterview.Application.Interfaces;
using AiInterview.Application.Services;
using AiInterview.Domain.Entities;
using AiInterview.Infrastructure.AI;
using AiInterview.Infrastructure.Documents;
using AiInterview.Infrastructure.Identity;
using AiInterview.Infrastructure.Persistence;
using AiInterview.Web.Controllers;
using AiInterview.Web.Services;
using AiInterview.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace AiInterview.Tests;

public sealed class AiConsentTests
{
    [Fact]
    public void ConsentIsStudentOnlyAndProtectedAndPersonalSettingsEndpointsAreGone()
    {
        Assert.Equal(Roles.Student, typeof(AiConsentController).GetCustomAttribute<AuthorizeAttribute>()!.Roles);
        var post = typeof(AiConsentController).GetMethods().Single(x => x.GetCustomAttribute<HttpPostAttribute>() is not null);
        Assert.NotNull(post.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        Assert.Null(typeof(HomeController).GetMethod("Setup"));
        Assert.DoesNotContain(typeof(HomeController).Assembly.GetTypes(), x => x.Name.StartsWith("AiSettings", StringComparison.Ordinal));
    }

    [Fact]
    public void SettingsHaveCascadeUserOwnershipAndOptimisticConcurrency()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=ModelMetadataOnly;Trusted_Connection=True;").Options);
        var entity = db.Model.FindEntityType(typeof(UserAiSettings))!;
        Assert.Equal("UserId", Assert.Single(entity.FindPrimaryKey()!.Properties).Name);
        var owner = Assert.Single(entity.GetForeignKeys());
        Assert.Equal(typeof(ApplicationUser), owner.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Cascade, owner.DeleteBehavior);
        Assert.True(entity.FindProperty(nameof(UserAiSettings.RowVersion))!.IsConcurrencyToken);
    }

    [SqlFact]
    public async Task DeletingUserAlsoDeletesOnlyThatUsersSettings()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var first = await sql.CreateStudentAsync();
        var second = await sql.CreateStudentAsync();
        await using var db = sql.Context();
        db.UserAiSettings.AddRange(new UserAiSettings { UserId = first.Id }, new UserAiSettings { UserId = second.Id });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await db.Users.Where(x => x.Id == first.Id).ExecuteDeleteAsync();
        Assert.Equal(second.Id, Assert.Single(await db.UserAiSettings.ToListAsync()).UserId);
    }

    [SqlFact]
    public async Task ConsentIsStoredOncePerStudentAndAskedAgainOnlyWhenTheProviderChanges()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync(consent: null);
        var other = await sql.CreateStudentAsync(consent: null);
        await using var db = sql.Context();
        var gemini = new AiConsentService(db, new FakeAi("Gemini"));
        Assert.Equal(new AiAccessState(AiAccess.ConsentRequired, "Gemini", owner.Email), await gemini.StateAsync(owner.Id, default));
        Assert.Equal("consent_required", (await Assert.ThrowsAsync<AiServiceException>(() => gemini.RequireAsync(owner.Id, default))).Code);

        Assert.True(await gemini.GrantAsync(owner.Id, "Gemini", default));
        var firstAt = (await db.Users.AsNoTracking().SingleAsync(x => x.Id == owner.Id)).AiConsentAt;
        Assert.NotNull(firstAt);
        await gemini.RequireAsync(owner.Id, default);
        Assert.Equal(AiAccess.Ready, (await gemini.StateAsync(owner.Id, default)).Access);
        await new AiConsentService(db, new FakeAi("Gemini", model: "another-model")).RequireAsync(owner.Id, default);
        Assert.False(await gemini.HasAsync(other.Id, default));

        var openAi = new AiConsentService(db, new FakeAi("OpenAI"));
        Assert.Equal(new AiAccessState(AiAccess.ConsentRequired, "OpenAI", owner.Email, "Gemini"), await openAi.StateAsync(owner.Id, default));
        Assert.False(await openAi.GrantAsync(owner.Id, "Gemini", default));
        Assert.False(await openAi.GrantAsync(owner.Id, null, default));
        Assert.Equal("Gemini", (await db.Users.AsNoTracking().SingleAsync(x => x.Id == owner.Id)).AiConsentProvider);
        Assert.True(await openAi.GrantAsync(owner.Id, "OpenAI", default));
        var changed = await db.Users.AsNoTracking().SingleAsync(x => x.Id == owner.Id);
        Assert.Equal("OpenAI", changed.AiConsentProvider);
        Assert.True(changed.AiConsentAt > firstAt);
        Assert.False(await gemini.HasAsync(owner.Id, default));
        Assert.Null((await db.Users.AsNoTracking().SingleAsync(x => x.Id == other.Id)).AiConsentProvider);
    }

    [SqlFact]
    public async Task AccessStatePutsServerAndEmailProblemsBeforeConsent()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync(consent: null);
        await using var db = sql.Context();
        await db.Users.Where(x => x.Id == owner.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.EmailConfirmed, false));
        async Task<AiAccess> Access(FakeAi ai, AiQuotaOptions? quota = null) =>
            (await new AiConsentService(db, ai, new StaticOptions(quota ?? new AiQuotaOptions())).StateAsync(owner.Id, default)).Access;
        Assert.Equal(AiAccess.ConsentRequired, await Access(new FakeAi("Gemini")));
        await db.Users.Where(x => x.Id == owner.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.EmailConfirmationRequired, true));
        Assert.Equal(AiAccess.Unavailable, await Access(new FakeAi("Gemini", configured: false)));
        Assert.Equal(AiAccess.Unavailable, await Access(new FakeAi("Gemini"), new AiQuotaOptions { SystemKeyEnabled = false }));
        Assert.Equal(AiAccess.EmailUnconfirmed, await Access(new FakeAi("Gemini")));
        Assert.Equal(AiAccess.ConsentRequired, await Access(new FakeAi("Gemini"), new AiQuotaOptions { RequireConfirmedEmail = false }));
        await db.Users.Where(x => x.Id == owner.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.EmailConfirmed, true));
        Assert.Equal(AiAccess.ConsentRequired, await Access(new FakeAi("Gemini")));
        var missing = await Assert.ThrowsAsync<AiServiceException>(() => new AiConsentService(db, new FakeAi("Gemini", configured: false)).RequireAsync(owner.Id, default));
        Assert.Equal(("not_configured", "AI chưa sẵn sàng. Hãy liên hệ quản trị viên."), (missing.Code, missing.Message));
    }

    [SqlFact]
    public async Task ConsentPageRejectsStaleProviderAndNeverRedirectsOutside()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync(consent: null);
        await using var db = sql.Context();
        var controller = Controller(new AiConsentController(new AiConsentService(db, new FakeAi("OpenAI"))), owner.Id);
        var page = Assert.IsType<AiConsentPageModel>(Assert.IsType<ViewResult>(await controller.Index("/Interviews/Create", default)).Model);
        Assert.Equal(new AiConsentPageModel("OpenAI", null, "/Interviews/Create", false), page);

        var stale = Assert.IsType<AiConsentPageModel>(Assert.IsType<ViewResult>(await controller.Index("Gemini", "/Profile", default)).Model);
        Assert.True(stale.ProviderChanged);
        Assert.Equal("/Profile", stale.ReturnUrl);
        Assert.Null((await db.Users.AsNoTracking().SingleAsync(x => x.Id == owner.Id)).AiConsentProvider);

        foreach (var (target, expected) in new[]
        {
            ("/Interviews/Room/1?tab=a", "/Interviews/Room/1?tab=a"), ("https://evil.example/", "/Dashboard"), ("//evil.example", "/Dashboard"),
            ("/\\evil.example", "/Dashboard"), ("javascript:alert(1)", "/Dashboard"), ("", "/Dashboard"), (null, "/Dashboard")
        })
            Assert.Equal(expected, Assert.IsType<LocalRedirectResult>(await controller.Index("OpenAI", target, default)).Url);
        Assert.Equal("OpenAI", (await db.Users.AsNoTracking().SingleAsync(x => x.Id == owner.Id)).AiConsentProvider);
    }

    [SqlFact]
    public async Task MissingConsentStopsEveryAiEntryPointWithoutLosingWork()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        await using var scope = sql.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ai = new FakeAi("Gemini");
        var interviews = Interviews(db, ai);
        var profiles = new ProfileService(db, scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(), new CvTextExtractor(), ai);
        var id = await interviews.CreateAsync(owner.Id, await Input(db), default);
        var session = await db.Sessions.SingleAsync(x => x.Id == id);
        session.Status = SessionStatus.InProgress;
        var answered = new InterviewTurn { SessionId = id, SequenceNumber = 1, MainQuestionNumber = 1, Question = "Câu 1", Status = TurnStatus.Answered, Answer = "Trả lời 1" };
        var pending = new InterviewTurn { SessionId = id, SequenceNumber = 2, MainQuestionNumber = 2, Question = "Câu 2" };
        var cv = new CvProfile { StudentId = owner.Id, FileName = "cv.pdf", ExtractedText = "Dự án C#" };
        var jd = new JobDescription { StudentId = owner.Id, Title = "JD", Content = "Cần C#" };
        db.AddRange(answered, pending, cv, jd);
        await db.SaveChangesAsync();
        await db.Users.Where(x => x.Id == owner.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.AiConsentProvider, (string?)null));
        db.ChangeTracker.Clear();
        async Task Blocked(Func<Task> call) => Assert.Equal("consent_required", (await Assert.ThrowsAsync<AiServiceException>(call)).Code);

        await Blocked(async () => await interviews.CreateAsync(owner.Id, await Input(db), default));
        await Blocked(() => profiles.AnalyzeCvAsync(owner.Id, cv.Id, default));
        await Blocked(() => profiles.CompareGapAsync(owner.Id, new CompareGapModel { CvId = cv.Id, JdId = jd.Id }, default));
        await interviews.DraftAsync(owner.Id, id, new DraftAnswerModel { TurnId = pending.Id, Answer = "Nháp" }, default);
        await interviews.AnswerAsync(owner.Id, id, new SubmitAnswerModel { TurnId = pending.Id, Answer = "Trả lời 2" }, default);
        await Blocked(() => interviews.GenerateNextAsync(owner.Id, id, null, default));
        await interviews.EndAsync(owner.Id, id, default);
        await Blocked(() => interviews.EvaluateAsync(owner.Id, id, null, default));
        Assert.Empty(ai.Requests);

        await using var verify = sql.Context();
        var saved = await verify.Sessions.Include(x => x.Turns).SingleAsync();
        Assert.Equal(SessionStatus.ReadyForEvaluation, saved.Status);
        Assert.Null(saved.OperationId);
        Assert.Equal(new[] { "Trả lời 1", "Trả lời 2" }, saved.Turns.OrderBy(x => x.SequenceNumber).Select(x => x.Answer));
    }

    [SqlFact]
    public async Task SpeechAndProfileActionsSendTheStudentToConsent()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        await using var scope = sql.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        var gemini = new GeminiAiService(http, scope.ServiceProvider.GetRequiredService<DbContextOptions<AppDbContext>>(),
            Options.Create(new GeminiOptions { ApiKey = "test-only-credential", Model = "test-model" }), new AiRequestLimiter(), true);
        var interviews = Interviews(db, gemini);
        var consent = new AiConsentService(db, gemini);
        var id = await interviews.CreateAsync(owner.Id, await Input(db), default);
        var turn = new InterviewTurn { SessionId = id, SequenceNumber = 1, MainQuestionNumber = 1, Question = "Câu 1" };
        var cv = new CvProfile { StudentId = owner.Id, FileName = "cv.pdf", ExtractedText = "Dự án C#" };
        var jd = new JobDescription { StudentId = owner.Id, Title = "JD", Content = "Cần C#" };
        db.AddRange(turn, cv, jd);
        await db.SaveChangesAsync();
        await db.Users.Where(x => x.Id == owner.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.AiConsentProvider, "OpenAI"));

        var speech = Assert.IsType<ObjectResult>(await Controller(new InterviewsController(interviews, db, gemini, consent), owner.Id).Speech(id, turn.Id, default));
        Assert.Equal(403, speech.StatusCode);
        Assert.Contains("consent_required", speech.Value!.ToString());
        var profiles = Controller(new ProfileController(new ProfileService(db, scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(), new CvTextExtractor(), gemini), consent), owner.Id);
        Assert.Equal("AiConsent", Assert.IsType<RedirectToActionResult>(await profiles.AnalyzeCv(cv.Id, default)).ControllerName);
        Assert.Equal("AiConsent", Assert.IsType<RedirectToActionResult>(await profiles.CompareGap(new CompareGapModel { CvId = cv.Id, JdId = jd.Id }, default)).ControllerName);
        Assert.Equal(0, handler.Calls);
        Assert.False(await db.AiRequestLogs.AnyAsync());
    }

    [SqlFact]
    public async Task ServerProviderIsUsedEvenWhenOldPersonalSettingsExist()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        await using (var db = sql.Context())
        {
            db.UserAiSettings.Add(new UserAiSettings { UserId = owner.Id, UsePersonalSettings = true, Provider = "OpenAI", ProtectedOpenAiApiKey = "protected-sample" });
            await db.SaveChangesAsync();
        }
        var queries = new QueryLog();
        await using var source = sql.Context();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(source.Database.GetConnectionString()).AddInterceptors(queries).Options;
        var handler = new RecordingHandler();
        var ai = new CurrentUserAiConfiguration(Options.Create(new AiProviderOptions { Provider = "Gemini" }),
            Options.Create(new GeminiOptions { ApiKey = "server-test-credential", Model = "server-model", MaxRetries = 0 }),
            Options.Create(new OpenAiOptions { ApiKey = "openai-test-credential" })).CreateService(new ClientFactory(handler), options, new AiRequestLimiter());
        Assert.Equal(("Gemini", "server-model"), (ai.Provider, ai.Model));
        await using var session = new AppDbContext(options);
        await new AiConsentService(session, ai).RequireAsync(owner.Id, default);
        await Assert.ThrowsAsync<AiServiceException>(() => ai.GenerateAsync<object>(new AiRequest(owner.Id, null, "question", "Return JSON.", new { }, new { type = "object" }), _ => null));
        Assert.Equal("generativelanguage.googleapis.com", handler.Host);
        Assert.DoesNotContain(queries.Commands, x => x.Contains("UserAiSettings", StringComparison.Ordinal));
        Assert.NotEmpty(queries.Commands);
        await using var verify = sql.Context();
        var log = await verify.AiRequestLogs.SingleAsync();
        Assert.Equal(("System", "Gemini", "server-model"), (log.KeySource, log.Provider, log.Model));
        Assert.Equal("protected-sample", (await verify.UserAiSettings.SingleAsync()).ProtectedOpenAiApiKey);
    }

    [SqlFact]
    public async Task OldSessionContinuesWithTheServerProviderAndOnlySharedSkills()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        var lecturer = await sql.CreateStudentAsync();
        await using var db = sql.Context();
        var ai = new FakeAi("Gemini") { Result = new AiInterview.Application.DTOs.QuestionResult { Question = "Bạn kiểm thử biên như thế nào?", SkillTags = ["Testing"] } };
        var interviews = Interviews(db, ai);
        var id = await interviews.CreateAsync(owner.Id, await Input(db), default);
        await db.Sessions.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.AiProvider, "OpenAI").SetProperty(x => x.Status, SessionStatus.AwaitingQuestion));
        var old = new InterviewTurn { SessionId = id, SequenceNumber = 1, MainQuestionNumber = 1, Question = "Câu cũ", Status = TurnStatus.Answered, Answer = "Trả lời cũ", SubmittedAt = DateTimeOffset.UtcNow };
        var classroom = new Classroom { LecturerId = lecturer.Id, Name = "Lớp X", JoinCode = Guid.NewGuid().ToString("N")[..16] };
        var shared = await db.QuestionSkillTags.Select(x => x.Skill).FirstAsync();
        db.AddRange(old, new SkillTag { Name = "Chủ đề chưa dùng" }, new QuestionBank
        {
            Content = "Câu của lớp X", PositionId = (await db.Positions.FirstAsync()).Id, Class = classroom,
            Tags = [new QuestionSkillTag { Skill = new SkillTag { Name = "Chủ đề riêng lớp X" } }, new QuestionSkillTag { Skill = shared }]
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        Assert.NotNull(await interviews.GenerateNextAsync(owner.Id, id, null, default));

        var skills = (string[])ai.Requests.Single().Data.GetType().GetProperty("knownSkills")!.GetValue(ai.Requests.Single().Data)!;
        Assert.DoesNotContain("Chủ đề riêng lớp X", skills);
        Assert.Contains(shared.Name, skills);
        Assert.Contains("Chủ đề chưa dùng", skills);
        await using var verify = sql.Context();
        var saved = await verify.Sessions.Include(x => x.Turns).SingleAsync(x => x.Id == id);
        Assert.Equal("Gemini", saved.AiProvider);
        Assert.Equal(("Câu cũ", "Trả lời cũ"), saved.Turns.Where(x => x.Id == old.Id).Select(x => (x.Question, x.Answer!)).Single());
    }

    private static InterviewService Interviews(AppDbContext db, IAiService ai) =>
        new(db, ai, new DeliveryAnalyticsService(), Options.Create(new GeminiOptions()));

    private static async Task<CreateInterviewModel> Input(AppDbContext db) => new()
    {
        PositionId = await db.Positions.Where(x => x.IsActive).OrderBy(x => x.Id).Select(x => x.Id).FirstAsync(),
        QuestionCount = 5, Kind = InterviewKind.Technical
    };

    private static T Controller<T>(T controller, string user) where T : Controller
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user), new Claim(ClaimTypes.Role, Roles.Student)], "Test")) };
        controller.ControllerContext = new ControllerContext { HttpContext = http, RouteData = new RouteData() };
        controller.Url = new LocalUrls(controller.ControllerContext);
        controller.TempData = new TempDataDictionary(http, new EmptyTempData());
        return controller;
    }

    private sealed class FakeAi(string provider, bool configured = true, string model = "fake") : IAiService
    {
        public string Provider => provider;
        public string Model => model;
        public bool IsConfigured => configured;
        public object? Result { get; init; }
        public List<AiRequest> Requests { get; } = [];
        public Task<T> GenerateAsync<T>(AiRequest request, Func<T, string?> validate, Func<string, Task>? onText = null, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            var result = Assert.IsType<T>(Result);
            Assert.Null(validate(result));
            return Task.FromResult(result);
        }
    }

    private sealed class StaticOptions(AiQuotaOptions value) : IOptionsMonitor<AiQuotaOptions>
    {
        public AiQuotaOptions CurrentValue => value;
        public AiQuotaOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<AiQuotaOptions, string?> listener) => null;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? Host { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Host = request.RequestUri!.Host;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{}", Encoding.UTF8, "application/json") });
        }
    }

    private sealed class ClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, false) { BaseAddress = new Uri(name == nameof(GeminiAiService) ? "https://generativelanguage.googleapis.com/" : "https://api.openai.com/") };
    }

    private sealed class QueryLog : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];
        public override ValueTask<InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(System.Data.Common.DbCommand command,
            CommandEventData eventData, InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class LocalUrls(ActionContext context) : UrlHelperBase(context)
    {
        public override string Action(UrlActionContext actionContext) => "/" + actionContext.Action;
        public override string RouteUrl(UrlRouteContext routeContext) => "/";
    }

    private sealed class EmptyTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
