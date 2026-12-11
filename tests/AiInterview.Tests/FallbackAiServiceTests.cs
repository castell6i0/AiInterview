using System.Net;
using System.Text;
using AiInterview.Application.Interfaces;
using AiInterview.Application.Services;
using AiInterview.Domain.Entities;
using AiInterview.Infrastructure.AI;
using AiInterview.Infrastructure.Persistence;
using AiInterview.Web.Services;
using AiInterview.Web.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace AiInterview.Tests;

public sealed class FallbackAiServiceTests
{
    private const string Hint = "A prior attempt could not complete or validate.";
    private readonly ManualTime time = new();
    private readonly AiProviderHealth health = new();
    private readonly Warnings warnings = new();

    [Fact]
    public async Task DailyQuotaSwitchesAtOnceAndSkipsTheProviderUntilItResets()
    {
        var gemini = new FakeAi("Gemini") { Answer = Fails("quota_daily") };
        var groq = new FakeAi("Groq") { Answer = Returns("câu hỏi") };
        var chain = Chain(gemini, groq);
        var shown = new List<string>();

        var call = chain.GenerateAsync<string>(Request(), _ => null, Collect(shown));

        Assert.True(call.IsCompletedSuccessfully);
        Assert.Equal("câu hỏi", await call);
        Assert.Equal(new[] { "", "câu hỏi" }, shown);
        var reset = GeminiAiService.NextQuotaReset(time.Now);
        time.Now = reset.AddSeconds(-1);
        await chain.GenerateAsync<string>(Request(), _ => null);
        Assert.Single(gemini.Requests);
        time.Now = reset.AddSeconds(1);
        await chain.GenerateAsync<string>(Request(), _ => null);
        Assert.Equal(2, gemini.Requests.Count);
        Assert.Equal(3, groq.Requests.Count);
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("quota")]
    [InlineData("unavailable")]
    [InlineData("network")]
    public async Task ShortFailuresSwitchAtOnceAndTryTheFirstProviderAgainAfterSixtySeconds(string code)
    {
        var first = new FakeAi("Gemini") { Answer = Fails(code) };
        var second = new FakeAi("Groq") { Answer = Returns("ok") };
        var chain = Chain(first, second);
        Assert.Equal("ok", await chain.GenerateAsync<string>(Request(), _ => null));
        time.Now += TimeSpan.FromSeconds(59);
        await chain.GenerateAsync<string>(Request(), _ => null);
        Assert.Single(first.Requests);
        time.Now += TimeSpan.FromSeconds(2);
        await chain.GenerateAsync<string>(Request(), _ => null);
        Assert.Equal(2, first.Requests.Count);
    }

    [Theory]
    [InlineData("Gemini", "quota_exhausted", false)]
    [InlineData("Groq", "quota_daily", false)]
    [InlineData("Gemini", "authentication", true)]
    [InlineData("Gemini", "invalid_request", true)]
    [InlineData("Gemini", "model_unavailable", true)]
    [InlineData("Gemini", "configuration", true)]
    public async Task AccountAndSetupFailuresPauseTheProviderForAnHour(string provider, string code, bool warned)
    {
        var first = new FakeAi(provider) { Answer = Fails(code) };
        var second = new FakeAi("OpenAI") { Answer = Returns("ok") };
        var chain = Chain(first, second);
        Assert.Equal("ok", await chain.GenerateAsync<string>(Request(), _ => null));
        time.Now += TimeSpan.FromMinutes(59);
        await chain.GenerateAsync<string>(Request(), _ => null);
        Assert.Single(first.Requests);
        time.Now += TimeSpan.FromMinutes(2);
        await chain.GenerateAsync<string>(Request(), _ => null);
        Assert.Equal(2, first.Requests.Count);
        Assert.Equal(warned, warnings.Messages.Any(x => x.Contains(provider) && x.Contains(code)));
    }

    [Theory]
    [InlineData("schema_rejected")]
    [InlineData("request_too_large")]
    public async Task RejectedRequestShapesSwitchProviderWithoutPausing(string code)
    {
        var first = new FakeAi("Gemini") { Answer = Fails(code) };
        var second = new FakeAi("Groq") { Answer = Returns("ok") };
        var chain = Chain(first, second);
        Assert.Equal("ok", await chain.GenerateAsync<string>(Request(), _ => null));
        Assert.Null(health.PausedUntil("Gemini", time.Now));
        await chain.GenerateAsync<string>(Request(), _ => null);
        Assert.Equal((2, 2), (first.Requests.Count, second.Requests.Count));
    }

    [Fact]
    public async Task TruncatedResultsWrapAroundLikeRejectedOnes()
    {
        var first = new FakeAi("Gemini") { Answer = Fails("truncated") };
        var second = new FakeAi("Groq") { Answer = Fails("truncated") };
        var error = await Assert.ThrowsAsync<AiServiceException>(() => Chain(first, second).GenerateAsync<string>(Request(), _ => null));
        Assert.Equal("truncated", error.Code);
        Assert.Equal((2, 1), (first.Requests.Count, second.Requests.Count));
        Assert.Contains(Hint, first.Requests[1].SystemInstruction);
        Assert.Null(health.PausedUntil("Gemini", time.Now));
        Assert.Null(health.PausedUntil("Groq", time.Now));
    }

    [Fact]
    public async Task RejectedResultsMoveOnWithTheRetryHintAndWrapAroundWithinThreeAttempts()
    {
        var first = new FakeAi("Gemini") { Answer = Returns("lặp lại") };
        var second = new FakeAi("Groq") { Answer = Returns("lặp lại") };
        var error = await Assert.ThrowsAsync<AiServiceException>(() =>
            Chain(first, second).GenerateAsync<string>(Request(), x => x == "lặp lại" ? "trùng câu cũ" : null));
        Assert.Equal("invalid_response", error.Code);
        Assert.Equal(2, first.Requests.Count);
        Assert.Single(second.Requests);
        Assert.DoesNotContain(Hint, first.Requests[0].SystemInstruction);
        Assert.StartsWith("Ask one question.", second.Requests[0].SystemInstruction);
        Assert.Contains(Hint, second.Requests[0].SystemInstruction);
        Assert.Contains(Hint, first.Requests[1].SystemInstruction);
        Assert.Null(health.PausedUntil("Gemini", time.Now));
    }

    [Fact]
    public async Task WhenEveryProviderIsPausedOnlyTheEarliestIsTriedOnce()
    {
        health.Pause("Gemini", time.Now.AddMinutes(10));
        health.Pause("Groq", time.Now.AddMinutes(5));
        var first = new FakeAi("Gemini") { Answer = Returns("ok") };
        var second = new FakeAi("Groq") { Answer = Fails("invalid_response") };
        var error = await Assert.ThrowsAsync<AiServiceException>(() => Chain(first, second).GenerateAsync<string>(Request(), _ => null));
        Assert.Equal("invalid_response", error.Code);
        Assert.Empty(first.Requests);
        Assert.Single(second.Requests);
    }

    [Fact]
    public async Task ModelNamesTheProviderThatAnswered()
    {
        var chain = Chain(new FakeAi("Gemini", "gemini-3.1-flash-lite") { Answer = Fails("unavailable") },
            new FakeAi("Groq", "openai/gpt-oss-120b") { Answer = Returns("ok") });
        Assert.Equal("Gemini/gemini-3.1-flash-lite", chain.Model);
        await chain.GenerateAsync<string>(Request(), _ => null);
        Assert.Equal("Groq/openai/gpt-oss-120b", chain.Model);
    }

    [Theory]
    [InlineData("blocked")]
    [InlineData("rate_limit")]
    [InlineData("system_quota_daily")]
    [InlineData("system_quota_monthly")]
    [InlineData("system_concurrency")]
    [InlineData("system_disabled")]
    [InlineData("email_unconfirmed")]
    [InlineData("account_locked")]
    [InlineData("logging_unavailable")]
    [InlineData("consent_required")]
    public async Task UserAndApplicationLimitsAreNotRetriedElsewhere(string code)
    {
        var second = new FakeAi("Groq") { Answer = Returns("ok") };
        var error = await Assert.ThrowsAsync<AiServiceException>(() =>
            Chain(new FakeAi("Gemini") { Answer = Fails(code) }, second).GenerateAsync<string>(Request(), _ => null));
        Assert.Equal(code, error.Code);
        Assert.Empty(second.Requests);
        Assert.Null(health.PausedUntil("Gemini", time.Now));
    }

    [Fact]
    public async Task CallerCancellationIsRethrownWithoutTryingAnotherProvider()
    {
        using var cancel = new CancellationTokenSource();
        var first = new FakeAi("Gemini") { Answer = (_, _, ct) => { cancel.Cancel(); ct.ThrowIfCancellationRequested(); return Task.FromResult(""); } };
        var second = new FakeAi("Groq") { Answer = Returns("ok") };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Chain(first, second).GenerateAsync<string>(Request(), _ => null, _ => Task.CompletedTask, cancel.Token));
        Assert.Empty(second.Requests);
        Assert.Null(health.PausedUntil("Gemini", time.Now));
    }

    [Fact]
    public async Task SilentStreamIsCancelledAfterTheFirstTextTimeoutAndTheNextProviderAnswers()
    {
        var first = new FakeAi("Gemini") { Answer = async (_, _, ct) => { await Task.Delay(Timeout.Infinite, ct); return ""; } };
        var second = new FakeAi("Groq") { Answer = Returns("ok") };
        var shown = new List<string>();
        var call = Chain(first, second).GenerateAsync<string>(Request(), _ => null, Collect(shown));
        time.Advance(TimeSpan.FromMilliseconds(299));
        Assert.False(call.IsCompleted);
        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal("ok", await call);
        Assert.Equal(new[] { "", "ok" }, shown);
        Assert.NotNull(health.PausedUntil("Gemini", time.Now));
    }

    [Fact]
    public async Task StreamThatStartsInTimeIsNotCancelledByTheFirstTextTimeout()
    {
        var release = new TaskCompletionSource();
        var first = new FakeAi("Gemini") { Answer = async (_, onText, ct) => { await onText!("{\"question"); await release.Task.WaitAsync(ct); return "ok"; } };
        var second = new FakeAi("Groq") { Answer = Returns("khác") };
        var call = Chain(first, second).GenerateAsync<string>(Request(), _ => null, _ => Task.CompletedTask);
        time.Advance(TimeSpan.FromSeconds(10));
        release.SetResult();
        Assert.Equal("ok", await call);
        Assert.Empty(second.Requests);
    }

    [Fact]
    public async Task ResetBeforeAnyTextStopsTheFirstTextTimerWithoutReachingTheCaller()
    {
        var release = new TaskCompletionSource();
        var first = new FakeAi("Groq")
        {
            Answer = async (_, onText, ct) =>
            {
                await onText!("");
                await release.Task.WaitAsync(ct);
                await onText("câu");
                await onText("");
                await onText("");
                await onText("câu hỏi");
                return "câu hỏi";
            }
        };
        var second = new FakeAi("Gemini") { Answer = Returns("khác") };
        var shown = new List<string>();

        var call = Chain(first, second).GenerateAsync<string>(Request(), _ => null, Collect(shown));
        time.Advance(TimeSpan.FromSeconds(10));
        release.SetResult();

        Assert.Equal("câu hỏi", await call);
        Assert.Equal(new[] { "câu", "", "câu hỏi" }, shown);
        Assert.Empty(second.Requests);
    }

    [Fact]
    public async Task WhenEveryProviderFailsTheLastErrorIsThrownUnchangedAfterResettingTheStreamOnEachSwitch()
    {
        var last = new AiServiceException("quota", "OpenAI đang giới hạn lượt gọi. Chờ một chút rồi thử lại.");
        var members = new[]
        {
            new FakeAi("Gemini") { Answer = Fails("unavailable") }, new FakeAi("Groq") { Answer = Fails("network") },
            new FakeAi("OpenAI") { Answer = (_, _, _) => throw last }
        };
        var shown = new List<string>();
        var error = await Assert.ThrowsAsync<AiServiceException>(() => Chain(members).GenerateAsync<string>(Request(), _ => null, Collect(shown)));
        Assert.Same(last, error);
        Assert.Equal(new[] { "", "" }, shown);
        Assert.All(members, x => Assert.Single(x.Requests));
    }

    [Fact]
    public void LabelAndLockDurationCoverOnlyConfiguredProvidersAndTheWholeBudget()
    {
        var chain = Chain(new FakeAi("Gemini", duration: TimeSpan.FromMinutes(1)),
            new FakeAi("OpenAI", configured: false, duration: TimeSpan.FromMinutes(10)), new FakeAi("Groq", duration: TimeSpan.FromMinutes(2)));
        Assert.Equal(("Gemini, Groq", true), (chain.Provider, chain.IsConfigured));
        Assert.Equal(TimeSpan.FromMinutes(6), chain.MaximumCallDuration);
        Assert.Equal(TimeSpan.FromMinutes(4), Chain(new FakeAi("A"), new FakeAi("B"), new FakeAi("C"), new FakeAi("D")).MaximumCallDuration);
        Assert.False(Chain(new FakeAi("Gemini", configured: false)).IsConfigured);
    }

    [Fact]
    public void GeminiOrOpenAiAloneStaySingleWithTheirRetriesAndEverythingElseIsAChainWithoutMemberRetries()
    {
        IAiService Create(AiProviderOptions ai, string geminiKey = "test-only-gemini", string openAiKey = "", string groqKey = "") =>
            new CurrentUserAiConfiguration(Options.Create(ai), Options.Create(new GeminiOptions { ApiKey = geminiKey }),
                Options.Create(new OpenAiOptions { ApiKey = openAiKey }), Options.Create(new OpenAiCompatibleOptions { Endpoints = [Groq(groqKey)] }), health, time)
            .CreateService(new Clients(new FailingHandler(), new FailingHandler()), new DbContextOptionsBuilder<AppDbContext>().Options, new AiRequestLimiter());

        Assert.Equal(new GeminiOptions().MaximumCallDuration, Assert.IsType<GeminiAiService>(Create(new AiProviderOptions())).MaximumCallDuration);
        Assert.Equal(new OpenAiOptions().MaximumCallDuration,
            Assert.IsType<OpenAiService>(Create(new AiProviderOptions { Provider = "OpenAI" }, openAiKey: "test-only-openai")).MaximumCallDuration);
        Assert.Equal(new OpenAiOptions().MaximumCallDuration,
            Assert.IsType<OpenAiService>(Create(new AiProviderOptions { Providers = ["Gemini", "OpenAI"] }, geminiKey: "", openAiKey: "test-only-openai")).MaximumCallDuration);
        Assert.Equal(new GeminiOptions().MaximumCallDuration,
            Assert.IsType<GeminiAiService>(Create(new AiProviderOptions { Providers = ["Groq", "Gemini", "OpenAI"] })).MaximumCallDuration);
        Assert.IsType<OpenAiCompatibleService>(Create(new AiProviderOptions { Providers = ["Groq"] }, geminiKey: ""));
        var groqAlone = Assert.IsType<FallbackAiService>(Create(new AiProviderOptions { Providers = ["Gemini", "Groq"] }, geminiKey: "", groqKey: "test-only-groq"));
        Assert.Equal(("Groq", "Groq/openai/gpt-oss-120b", 3 * Groq("").MaximumCallDuration), (groqAlone.Provider, groqAlone.Model, groqAlone.MaximumCallDuration));
        var chain = Assert.IsType<FallbackAiService>(Create(new AiProviderOptions { Providers = ["Gemini", "OpenAI", "Groq"] }, openAiKey: "test-only-openai"));
        Assert.Equal("Gemini, OpenAI", chain.Provider);
        Assert.Equal(3 * new GeminiOptions { MaxRetries = 0 }.MaximumCallDuration, chain.MaximumCallDuration);
    }

    [Fact]
    public void ChainSettingsAreCheckedAtStartup()
    {
        var endpoints = new OpenAiCompatibleOptions { Endpoints = [Groq("")] };
        Assert.True(new AiProviderOptions().IsValid(endpoints));
        Assert.True(new AiProviderOptions { Providers = ["Gemini", "Groq", "OpenAI"] }.IsValid(endpoints));
        Assert.False(new AiProviderOptions { Providers = ["Gemini", "gemini"] }.IsValid(endpoints));
        Assert.False(new AiProviderOptions { Providers = ["Gemini", "Cerebras"] }.IsValid(endpoints));
        Assert.False(new AiProviderOptions { Provider = "Groq" }.IsValid(endpoints));
        Assert.False(new AiProviderOptions { FirstTextTimeoutSeconds = 0 }.IsValid(endpoints));
        var long20 = Enumerable.Range(0, 5).Select(i => new OpenAiCompatibleEndpoint { Name = $"Provider-Name-{i:D6}", BaseUrl = "https://example.com/v1", Model = "m" }).ToList();
        Assert.False(new AiProviderOptions { Providers = long20.Select(x => x.Name).ToList() }.IsValid(new OpenAiCompatibleOptions { Endpoints = long20 }));
    }

    [SqlFact]
    public async Task JsonObjectFallbackSlowerThanTheFirstTextTimeoutStillAnswersAndIsRemembered()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        using var scope = sql.Services.CreateScope();
        var handler = new SchemaRejectingHandler();
        var gemini = new FakeAi("Gemini") { Answer = Fails("unavailable") };
        var chain = new FallbackAiService([Compatible(handler, scope), gemini], health, time, TimeSpan.FromSeconds(2), warnings);
        var shown = new List<string>();

        var call = chain.GenerateAsync<Sample>(Request(owner.Id), _ => null, Collect(shown));
        await handler.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(30));
        time.Advance(TimeSpan.FromSeconds(2.5));
        handler.Release.SetResult();

        Assert.True((await call).Ready);
        Assert.Null(health.PausedUntil("Groq", time.Now));
        Assert.Empty(gemini.Requests);
        Assert.Equal(new[] { "{\"ready\":true}" }, shown);
        Assert.True((await chain.GenerateAsync<Sample>(Request(owner.Id), _ => null, Collect(shown))).Ready);
        Assert.Equal(new[] { "{\"ready\":true}", "{\"ready\":true}" }, shown);
        Assert.Equal(new[] { "json_schema", "json_object", "json_object" }, handler.Formats);
    }

    [SqlFact]
    public async Task RememberedJsonObjectCallSlowerThanTheFirstTextTimeoutStillAnswers()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        using var scope = sql.Services.CreateScope();
        var handler = new SchemaRejectingHandler();
        var groq = Compatible(handler, scope);
        handler.Release.SetResult();
        await groq.GenerateAsync<Sample>(Request(owner.Id), _ => null, _ => Task.CompletedTask);
        handler.Waiting = new();
        handler.Release = new();
        var gemini = new FakeAi("Gemini") { Answer = Fails("unavailable") };

        var call = new FallbackAiService([groq, gemini], health, time, TimeSpan.FromSeconds(2), warnings)
            .GenerateAsync<Sample>(Request(owner.Id), _ => null, _ => Task.CompletedTask);
        await handler.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(30));
        time.Advance(TimeSpan.FromSeconds(2.5));
        handler.Release.SetResult();

        Assert.True((await call).Ready);
        Assert.Equal(new[] { "json_schema", "json_object", "json_object" }, handler.Formats);
        Assert.Null(health.PausedUntil("Groq", time.Now));
        Assert.Empty(gemini.Requests);
    }

    [SqlFact]
    public async Task OpenAiCompatibleProviderAloneDoesNotShowAResetWhenItFallsBackToJsonObject()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        using var scope = sql.Services.CreateScope();
        var handler = new SchemaRejectingHandler();
        handler.Release.SetResult();
        var endpoint = new OpenAiCompatibleEndpoint { Name = "Groq", BaseUrl = "https://api.groq.com/openai/v1", ApiKey = "test-only-groq", Model = "schema-test/" + Guid.NewGuid().ToString("N") };
        var ai = new CurrentUserAiConfiguration(Options.Create(new AiProviderOptions { Providers = ["Gemini", "Groq"] }), Options.Create(new GeminiOptions()),
                Options.Create(new OpenAiOptions()), Options.Create(new OpenAiCompatibleOptions { Endpoints = [endpoint] }), health, time, warnings)
            .CreateService(new Clients(new FailingHandler(), handler), scope.ServiceProvider.GetRequiredService<DbContextOptions<AppDbContext>>(), new AiRequestLimiter());
        var shown = new List<string>();

        Assert.True((await ai.GenerateAsync<Sample>(Request(owner.Id), _ => null, Collect(shown))).Ready);
        Assert.True((await ai.GenerateAsync<Sample>(Request(owner.Id), _ => null, Collect(shown))).Ready);

        Assert.Equal(new[] { "{\"ready\":true}", "{\"ready\":true}" }, shown);
        Assert.Equal(new[] { "json_schema", "json_object", "json_object" }, handler.Formats);
        Assert.Equal($"Groq/{endpoint.Model}", ai.Model);
    }

    [SqlFact]
    public async Task GeminiTimeoutInsideTheChainSendsOneHttpRequestThenTheNextProviderAnswers()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        using var scope = sql.Services.CreateScope();
        var gemini = new CountingHandler(_ => throw new TaskCanceledException());
        var groq = new CountingHandler(_ => Completion("{\"ready\":true}"));
        var ai = Configuration().CreateService(new Clients(gemini, groq), scope.ServiceProvider.GetRequiredService<DbContextOptions<AppDbContext>>(), new AiRequestLimiter());

        Assert.True((await ai.GenerateAsync<Sample>(Request(owner.Id), _ => null)).Ready);

        Assert.Equal((1, 1), (gemini.Calls, groq.Calls));
        Assert.Equal("Groq/openai/gpt-oss-120b", ai.Model);
        await using var db = sql.Context();
        Assert.Equal(new[] { ("Gemini", "timeout"), ("Groq", "success") },
            (await db.AiRequestLogs.OrderBy(x => x.Id).ToListAsync()).Select(x => (x.Provider, x.Status)));
    }

    [SqlFact]
    public async Task AfterADailyQuotaErrorLaterRequestsDoNotCallThatProvider()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var owner = await sql.CreateStudentAsync();
        using var scope = sql.Services.CreateScope();
        var gemini = new CountingHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        { Content = new StringContent("{\"error\":{\"code\":429,\"details\":[{\"violations\":[{\"quotaId\":\"GenerateRequestsPerDayPerProjectPerModel-FreeTier\"}]}]}}") });
        var groq = new CountingHandler(_ => Completion("{\"ready\":true}"));
        var dbOptions = scope.ServiceProvider.GetRequiredService<DbContextOptions<AppDbContext>>();

        for (var request = 0; request < 3; request++)
            Assert.True((await Configuration().CreateService(new Clients(gemini, groq), dbOptions, new AiRequestLimiter()).GenerateAsync<Sample>(Request(owner.Id), _ => null)).Ready);

        Assert.Equal((1, 3), (gemini.Calls, groq.Calls));
        await using var db = sql.Context();
        var logs = await db.AiRequestLogs.ToListAsync();
        Assert.Equal("quota_daily", Assert.Single(logs, x => x.Provider == "Gemini").Status);
        Assert.Equal(3, logs.Count(x => x.Provider == "Groq" && x.Status == "success" && x.InputTokens == 9));
    }

    [SqlFact]
    public async Task WhenEveryProviderFailsTheStudentSeesTheUsualErrorAndKeepsSavedAnswers()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        const string label = "Gemini, Groq, OpenRouter";
        var owner = await sql.CreateStudentAsync(consent: label);
        await using var db = sql.Context();
        var last = new AiServiceException("unavailable", "OpenRouter tạm thời không khả dụng. Vui lòng thử lại sau.");
        var chain = Chain(new FakeAi("Gemini") { Answer = Fails("quota_daily") }, new FakeAi("Groq") { Answer = Fails("timeout") },
            new FakeAi("OpenRouter") { Answer = (_, _, _) => throw last });
        var interviews = new InterviewService(db, chain, new DeliveryAnalyticsService(), Options.Create(new GeminiOptions()));
        var id = await interviews.CreateAsync(owner.Id, new CreateInterviewModel
        {
            PositionId = await db.Positions.Where(x => x.IsActive).OrderBy(x => x.Id).Select(x => x.Id).FirstAsync(), QuestionCount = 5, Kind = InterviewKind.Technical
        }, default);
        (await db.Sessions.SingleAsync(x => x.Id == id)).Status = SessionStatus.InProgress;
        db.Add(new InterviewTurn { SessionId = id, SequenceNumber = 1, MainQuestionNumber = 1, Question = "Câu 1", Status = TurnStatus.Answered, Answer = "Trả lời 1" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        Assert.Same(last, await Assert.ThrowsAsync<AiServiceException>(() => interviews.GenerateNextAsync(owner.Id, id, null, default)));

        await using var verify = sql.Context();
        var saved = await verify.Sessions.Include(x => x.Turns).SingleAsync(x => x.Id == id);
        Assert.Equal((label, SessionStatus.InProgress, (Guid?)null), (saved.AiProvider, saved.Status, saved.OperationId));
        Assert.Equal(("Câu 1", "Trả lời 1"), saved.Turns.Select(x => (x.Question, x.Answer!)).Single());
        Assert.Equal(label, (await verify.Users.SingleAsync(x => x.Id == owner.Id)).AiConsentProvider);
    }

    private FallbackAiService Chain(params IAiService[] members) => new(members, health, time, TimeSpan.FromMilliseconds(300), warnings);

    private CurrentUserAiConfiguration Configuration() => new(Options.Create(new AiProviderOptions { Providers = ["Gemini", "Groq"] }),
        Options.Create(new GeminiOptions { ApiKey = "test-only-gemini", Model = "test-model" }), Options.Create(new OpenAiOptions()),
        Options.Create(new OpenAiCompatibleOptions { Endpoints = [Groq("test-only-groq")] }), health, time, warnings);

    private static OpenAiCompatibleService Compatible(HttpMessageHandler handler, IServiceScope scope) => new(new HttpClient(handler),
        scope.ServiceProvider.GetRequiredService<DbContextOptions<AppDbContext>>(),
        new OpenAiCompatibleEndpoint { Name = "Groq", BaseUrl = "https://api.groq.com/openai/v1", ApiKey = "test-only-groq", Model = "schema-test/" + Guid.NewGuid().ToString("N") },
        new AiRequestLimiter());

    private static OpenAiCompatibleEndpoint Groq(string key) => new()
    { Name = "Groq", BaseUrl = "https://api.groq.com/openai/v1", ApiKey = key, Model = "openai/gpt-oss-120b" };

    private static AiRequest Request(string user = "user") => new(user, null, "question", "Ask one question.", new { cv = "Dự án C#" },
        new { type = "object", properties = new { ready = new { type = "boolean" } }, required = new[] { "ready" }, additionalProperties = false });

    private static HttpResponseMessage Completion(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new
        { choices = new[] { new { message = new { content }, finish_reason = "stop" } }, usage = new { prompt_tokens = 9, completion_tokens = 3 } }), Encoding.UTF8, "application/json")
    };

    private static Func<string, Task> Collect(List<string> shown) => text => { shown.Add(text); return Task.CompletedTask; };

    private static Func<int, Func<string, Task>?, CancellationToken, Task<string>> Returns(string text) =>
        async (_, onText, _) => { if (onText is not null) await onText(text); return text; };

    private static Func<int, Func<string, Task>?, CancellationToken, Task<string>> Fails(string code) =>
        (_, _, _) => throw new AiServiceException(code, $"Lỗi {code} của nhà cung cấp.");

    private sealed record Sample(bool Ready);

    private sealed class FakeAi(string provider, string model = "fake-model", bool configured = true, TimeSpan? duration = null) : IAiService
    {
        public string Provider => provider;
        public string Model => model;
        public bool IsConfigured => configured;
        public TimeSpan MaximumCallDuration => duration ?? TimeSpan.FromMinutes(1);
        public List<AiRequest> Requests { get; } = [];
        public Func<int, Func<string, Task>?, CancellationToken, Task<string>> Answer { get; init; } = Returns("ok");

        public async Task<T> GenerateAsync<T>(AiRequest request, Func<T, string?> validate, Func<string, Task>? onText = null, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            var value = (T)(object)await Answer(Requests.Count, onText, cancellationToken);
            if (validate(value) is not null) throw GeminiProtocol.Malformed();
            return value;
        }
    }

    private sealed class ManualTime : TimeProvider
    {
        private readonly List<ManualTimer> timers = [];
        public DateTimeOffset Now { get; set; } = new(2026, 12, 11, 3, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state);
            timer.Change(dueTime, period);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            ManualTimer[] due;
            lock (timers)
            {
                Now += by;
                due = timers.Where(x => x.Due <= Now).ToArray();
                timers.RemoveAll(x => x.Due <= Now);
            }
            foreach (var timer in due) timer.Fire();
        }

        private sealed class ManualTimer(ManualTime owner, TimerCallback callback, object? state) : ITimer
        {
            public DateTimeOffset Due { get; private set; }
            public void Fire() => callback(state);

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (owner.timers)
                {
                    owner.timers.Remove(this);
                    if (dueTime == Timeout.InfiniteTimeSpan) return true;
                    Due = owner.Now + dueTime;
                    owner.timers.Add(this);
                }
                return true;
            }

            public void Dispose() { lock (owner.timers) owner.timers.Remove(this); }
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }

    private sealed class SchemaRejectingHandler : HttpMessageHandler
    {
        public List<string?> Formats { get; } = [];
        public TaskCompletionSource Waiting { get; set; } = new();
        public TaskCompletionSource Release { get; set; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var body = System.Text.Json.JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var format = body.RootElement.GetProperty("response_format").GetProperty("type").GetString();
            Formats.Add(format);
            if (format == "json_schema")
                return new HttpResponseMessage(HttpStatusCode.BadRequest)
                { Content = new StringContent("{\"error\":{\"message\":\"json_schema with stream is not supported\",\"type\":\"invalid_request_error\"}}") };
            Waiting.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return Completion("{\"ready\":true}");
        }
    }

    private sealed class Warnings : ILogger<FallbackAiService>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning) Messages.Add(formatter(state, exception));
        }
    }

    private sealed class CountingHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(respond(request));
        }
    }

    private sealed class FailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new InvalidOperationException("Không được gọi mạng trong test này.");
    }

    private sealed class Clients(HttpMessageHandler gemini, HttpMessageHandler compatible) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => name switch
        {
            nameof(GeminiAiService) => new HttpClient(gemini, false),
            nameof(OpenAiCompatibleService) => new HttpClient(compatible, false),
            _ => new HttpClient(new FailingHandler())
        };
    }
}
