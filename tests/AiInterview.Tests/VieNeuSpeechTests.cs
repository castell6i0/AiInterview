using System.Buffers.Binary;
using System.Net;
using System.Runtime;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using AiInterview.Application.Interfaces;
using AiInterview.Application.Services;
using AiInterview.Domain.Entities;
using AiInterview.Infrastructure.AI;
using AiInterview.Infrastructure.Persistence;
using AiInterview.Web.Controllers;
using AiInterview.Web.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AiInterview.Tests;

public sealed class VieNeuSpeechTests
{
    private static readonly byte[] Pcm = Enumerable.Range(0, 4000).Select(x => (byte)(x * 7)).ToArray();
    private static readonly byte[] GeminiBytes = "gemini-audio"u8.ToArray();

    [Fact]
    public async Task OpenAsyncSendsTheLanguageVoiceAsNfcAt24kHzAndSkipsAnEmptyBaseUrl()
    {
        var handler = new Handler((_, _) => Task.FromResult(Audio(Wav(Pcm))));
        var service = Service(handler, new VieNeuSpeechOptions { BaseUrl = " http://vieneu.test/base/ ", VoiceVietnamese = "Hải Đăng".Normalize(NormalizationForm.FormD), VoiceEnglish = "Ngọc Huyền" });

        using (var vietnamese = await service.OpenAsync("Xin chào", InterviewLanguage.Vietnamese, default)) Assert.NotNull(vietnamese);
        using (var english = await service.OpenAsync("Hello", InterviewLanguage.English, default)) Assert.NotNull(english);

        Assert.All(handler.Requests, x => Assert.Equal("http://vieneu.test/base/v1/audio/speech", x.Uri.ToString()));
        Assert.Equal(("Hải Đăng", "Xin chào", "wav", 24000), Body(handler.Requests[0].Body));
        Assert.Equal(("Ngọc Huyền", "Hello", "wav", 24000), Body(handler.Requests[1].Body));
        Assert.True(service.IsAvailable);
        var off = Service(handler, new VieNeuSpeechOptions { BaseUrl = " " });
        Assert.False(off.IsAvailable);
        Assert.Null(await off.OpenAsync("Xin chào", InterviewLanguage.Vietnamese, default));
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task ConnectionFailurePausesVieNeuForTheCooldownButBusyAndServerErrorsDoNot()
    {
        var time = new ManualTime();
        var handler = new Handler((call, _) => call == 1 ? throw new HttpRequestException(HttpRequestError.ConnectionError, "refused")
            : Task.FromResult(new HttpResponseMessage(call == 2 ? HttpStatusCode.TooManyRequests : HttpStatusCode.InternalServerError)));
        var service = Service(handler, new VieNeuSpeechOptions { BaseUrl = "http://vieneu.test", CooldownSeconds = 30 }, time);

        Assert.True(service.IsAvailable);
        Assert.Null(await service.OpenAsync("Câu hỏi", InterviewLanguage.Vietnamese, default));
        time.Now += TimeSpan.FromSeconds(29);
        Assert.False(service.IsAvailable);
        Assert.Null(await service.OpenAsync("Câu hỏi", InterviewLanguage.Vietnamese, default));
        Assert.Equal(1, handler.Calls);
        time.Now += TimeSpan.FromSeconds(2);
        Assert.True(service.IsAvailable);
        Assert.Null(await service.OpenAsync("Câu hỏi", InterviewLanguage.Vietnamese, default));
        Assert.Null(await service.OpenAsync("Câu hỏi", InterviewLanguage.Vietnamese, default));
        Assert.Null(await service.OpenAsync("Câu hỏi", InterviewLanguage.Vietnamese, default));
        Assert.Equal(4, handler.Calls);
    }

    [Fact]
    public async Task SlowHeadersGiveUpAfterTheStartTimeoutWhileCallerCancellationPropagates()
    {
        var handler = new Handler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); throw new InvalidOperationException(); });
        var service = Service(handler, new VieNeuSpeechOptions { BaseUrl = "http://vieneu.test", StartTimeoutSeconds = 1 });

        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Null(await service.OpenAsync("Câu hỏi", InterviewLanguage.Vietnamese, default));
        Assert.InRange(watch.Elapsed, TimeSpan.FromSeconds(0.9), TimeSpan.FromSeconds(10));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.OpenAsync("Câu hỏi", InterviewLanguage.Vietnamese, cancelled.Token));
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public void WavHeaderIsRewrittenFromTheRealDataChunk()
    {
        var audio = Wav(Pcm, [(byte)'L', (byte)'I', (byte)'S', (byte)'T', 3, 0, 0, 0, 1, 2, 3, 0]);

        Assert.True(VieNeuSpeechService.TryFixWavHeader(audio));

        AssertFixed(audio, 56);
        Assert.Equal(Pcm, audio[56..]);
        Assert.False(VieNeuSpeechService.TryFixWavHeader("RIFX"u8.ToArray().Concat(audio[4..]).ToArray()));
        Assert.False(VieNeuSpeechService.TryFixWavHeader(audio[..40]));
        Assert.False(VieNeuSpeechService.TryFixWavHeader([]));
    }

    [Fact]
    public void OptionsAcceptOnlyAnEmptyOrHttpBaseUrlAndBoundedVoicesAndTimeouts()
    {
        Assert.True(new VieNeuSpeechOptions().IsValid());
        Assert.True(new VieNeuSpeechOptions { BaseUrl = "http://127.0.0.1:8000" }.IsValid());
        Assert.True(new VieNeuSpeechOptions { BaseUrl = "https://tts.example.test/vieneu/" }.IsValid());
        Assert.False(new VieNeuSpeechOptions { BaseUrl = "ftp://127.0.0.1" }.IsValid());
        Assert.False(new VieNeuSpeechOptions { BaseUrl = "127.0.0.1:8000" }.IsValid());
        Assert.False(new VieNeuSpeechOptions { BaseUrl = "http://user:pass@127.0.0.1" }.IsValid());
        Assert.False(new VieNeuSpeechOptions { VoiceEnglish = " " }.IsValid());
        Assert.False(new VieNeuSpeechOptions { VoiceVietnamese = new string('a', 65) }.IsValid());
        Assert.False(new VieNeuSpeechOptions { StartTimeoutSeconds = 0 }.IsValid());
        Assert.False(new VieNeuSpeechOptions { StartTimeoutSeconds = 20, TimeoutSeconds = 10 }.IsValid());
        Assert.False(new VieNeuSpeechOptions { CooldownSeconds = -1 }.IsValid());
    }

    [SqlFact]
    public async Task VieNeuStreamsWithTheSessionVoiceForAnyProviderAndTheNextReadComesFromTheServerCache()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var (user, session, turn) = await SeedAsync(sql, "OpenAI", InterviewLanguage.English, "Explain this code:\n```csharp\nvar hidden = 42;\n```\nWhat would you change?");
        var streamed = Wav(Pcm);
        var handler = new Handler((_, _) => Task.FromResult(Audio(streamed)));
        await using var services = Services(sql, handler, null, new VieNeuSpeechOptions { BaseUrl = "http://vieneu.test", VoiceVietnamese = "Hải Đăng", VoiceEnglish = "Ngọc Huyền" });
        var ai = new FakeAi("OpenAI");

        var (first, firstHttp) = await SpeechAsync(sql, ai, services, user, session, turn);
        var (second, secondHttp) = await SpeechAsync(sql, ai, services, user, session, turn);

        Assert.IsType<EmptyResult>(first);
        Assert.Equal(("audio/wav", "vieneu", "no-store"), (firstHttp.Response.ContentType, firstHttp.Response.Headers["X-Speech-Source"].ToString(), firstHttp.Response.Headers.CacheControl.ToString()));
        Assert.Equal(streamed, Body(firstHttp));
        var (voice, input, format, rate) = Body(Assert.Single(handler.Requests).Body);
        Assert.Equal(("Ngọc Huyền", "wav", 24000), (voice, format, rate));
        Assert.Contains("Explain this code:", input);
        Assert.Contains("What would you change?", input);
        Assert.DoesNotContain("hidden", input);
        var cached = Assert.IsType<FileContentResult>(second);
        Assert.Equal(("audio/wav", "private, max-age=86400"), (cached.ContentType, secondHttp.Response.Headers.CacheControl.ToString()));
        AssertFixed(cached.FileContents, 44);
        Assert.Equal(streamed[44..], cached.FileContents[44..]);
        await using var db = sql.Context();
        Assert.False(await db.AiRequestLogs.AnyAsync());
    }

    [SqlFact]
    public async Task VieNeuFailuresFallBackToGeminiOnlyWhenGeminiHasAKey()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var (user, session, turn) = await SeedAsync(sql, "Groq, Gemini");
        var turns = new List<Guid> { turn };
        await using (var db = sql.Context())
        {
            for (var n = 2; n <= 5; n++) { var next = new InterviewTurn { SessionId = session, SequenceNumber = n, MainQuestionNumber = n, Question = $"Câu {n}?" }; db.Turns.Add(next); turns.Add(next.Id); }
            await db.SaveChangesAsync();
        }
        var time = new ManualTime();
        var vieNeu = new Handler((call, _) => call == 3 ? throw new HttpRequestException(HttpRequestError.ConnectionError, "refused")
            : Task.FromResult(new HttpResponseMessage(call == 1 ? HttpStatusCode.TooManyRequests : HttpStatusCode.InternalServerError)));
        var gemini = new Handler((_, _) => Task.FromResult(GeminiAudio()));
        var ai = new FakeAi("Groq, Gemini");
        await using var services = Services(sql, vieNeu, Gemini(sql, gemini, "test-only-credential"), new VieNeuSpeechOptions { BaseUrl = "http://vieneu.test" }, time);

        foreach (var id in turns.Take(4))
        {
            var (result, http) = await SpeechAsync(sql, ai, services, user, session, id);
            Assert.Equal(GeminiBytes, Assert.IsType<FileContentResult>(result).FileContents);
            Assert.Equal("gemini", http.Response.Headers["X-Speech-Source"].ToString());
        }
        Assert.Equal((3, 4), (vieNeu.Calls, gemini.Calls));

        var withoutKey = new Handler((_, _) => Task.FromResult(GeminiAudio()));
        await using var keyless = Services(sql, vieNeu, Gemini(sql, withoutKey, ""), new VieNeuSpeechOptions { BaseUrl = "http://vieneu.test" });
        Assert.IsType<NotFoundResult>((await SpeechAsync(sql, ai, keyless, user, session, turns[4])).Result);
        Assert.Equal((4, 0), (vieNeu.Calls, withoutKey.Calls));
    }

    [SqlFact]
    public async Task SilentVieNeuFallsBackToGeminiEvenWhenTheStartTimeoutEqualsTheTotalTimeout()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var (user, session, turn) = await SeedAsync(sql, "Gemini");
        var vieNeu = new Handler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); throw new InvalidOperationException(); });
        var gemini = new Handler((_, _) => Task.FromResult(GeminiAudio()));
        await using var services = Services(sql, vieNeu, Gemini(sql, gemini, "test-only-credential"), new VieNeuSpeechOptions { BaseUrl = "http://vieneu.test", StartTimeoutSeconds = 1, TimeoutSeconds = 1 });

        var (result, http) = await SpeechAsync(sql, new FakeAi("Gemini"), services, user, session, turn);

        Assert.Equal(GeminiBytes, Assert.IsType<FileContentResult>(result).FileContents);
        Assert.Equal("gemini", http.Response.Headers["X-Speech-Source"].ToString());
        Assert.Equal((1, 1), (vieNeu.Calls, gemini.Calls));
    }

    [SqlFact]
    public async Task GeminiSpeechNeedsAnExactGeminiConsentAndOwnershipAndConsentAreCheckedBeforeAnySource()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var openAi = await SeedAsync(sql, "OpenAI");
        var lookalike = await SeedAsync(sql, "Gemini-Pro, Groq");
        var noConsent = await SeedAsync(sql, null);
        var vieNeu = new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        var gemini = new Handler((_, _) => Task.FromResult(GeminiAudio()));
        await using var services = Services(sql, vieNeu, Gemini(sql, gemini, "test-only-credential"), new VieNeuSpeechOptions { BaseUrl = "http://vieneu.test" });

        Assert.IsType<NotFoundResult>((await SpeechAsync(sql, new FakeAi("OpenAI"), services, openAi.User, openAi.Session, openAi.Turn)).Result);
        Assert.IsType<NotFoundResult>((await SpeechAsync(sql, new FakeAi("Gemini-Pro, Groq"), services, lookalike.User, lookalike.Session, lookalike.Turn)).Result);
        Assert.Equal((2, 0), (vieNeu.Calls, gemini.Calls));

        Assert.IsType<NotFoundResult>((await SpeechAsync(sql, new FakeAi("OpenAI"), services, openAi.User, lookalike.Session, lookalike.Turn)).Result);
        var denied = Assert.IsType<ObjectResult>((await SpeechAsync(sql, new FakeAi("OpenAI"), services, noConsent.User, noConsent.Session, noConsent.Turn)).Result);
        Assert.Equal(403, denied.StatusCode);
        Assert.Contains("consent_required", denied.Value!.ToString());
        Assert.Equal((2, 0), (vieNeu.Calls, gemini.Calls));
        await using var db = sql.Context();
        Assert.False(await db.AiRequestLogs.AnyAsync());
    }

    [SqlFact]
    public async Task AStreamBrokenMidwayIsNotCachedAndTheNextReadAsksVieNeuAgain()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var (user, session, turn) = await SeedAsync(sql, "Gemini");
        var full = Wav(Pcm);
        var broken = new Feed();
        broken.Send(full[..44]);
        broken.Send(full[44..1000]);
        broken.End(new IOException("VieNeu stopped"));
        var handler = new Handler((call, _) => Task.FromResult(call == 1 ? Audio(broken) : Audio(full)));
        await using var services = Services(sql, handler, null, new VieNeuSpeechOptions { BaseUrl = "http://vieneu.test" });
        var ai = new FakeAi("Gemini");

        var (first, firstHttp) = await SpeechAsync(sql, ai, services, user, session, turn);
        var (second, secondHttp) = await SpeechAsync(sql, ai, services, user, session, turn);
        var (third, _) = await SpeechAsync(sql, ai, services, user, session, turn);

        Assert.IsType<EmptyResult>(first);
        Assert.Equal(full[..1000], Body(firstHttp));
        Assert.IsType<EmptyResult>(second);
        Assert.Equal(full, Body(secondHttp));
        AssertFixed(Assert.IsType<FileContentResult>(third).FileContents, 44);
        Assert.Equal(2, handler.Calls);
    }

    [SqlFact]
    public async Task StreamedAudioOfExactlyEightMegabytesIsCachedButOneByteMoreIsNot()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var (user, session, turn) = await SeedAsync(sql, "Gemini");
        var ai = new FakeAi("Gemini");
        foreach (var (length, cached) in new[] { (8 << 20, true), ((8 << 20) + 2, false) })
        {
            var full = Wav(new byte[length - 44]);
            var handler = new Handler((_, _) => Task.FromResult(Audio(full)));
            await using var services = Services(sql, handler, null, new VieNeuSpeechOptions { BaseUrl = "http://vieneu.test" });

            var (first, firstHttp) = await SpeechAsync(sql, ai, services, user, session, turn);
            var (second, _) = await SpeechAsync(sql, ai, services, user, session, turn);

            Assert.IsType<EmptyResult>(first);
            Assert.True(full.AsSpan().SequenceEqual(Body(firstHttp)));
            if (cached) AssertFixed(Assert.IsType<FileContentResult>(second).FileContents, 44);
            else Assert.IsType<EmptyResult>(second);
            Assert.Equal(cached ? 1 : 2, handler.Calls);
        }
    }

    [SqlFact]
    public async Task ConcurrentReadsShareOneVieNeuStreamAndAWaiterRetriesWhenTheFirstReaderLeaves()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var (user, session, turn) = await SeedAsync(sql, "Gemini");
        var ai = new FakeAi("Gemini");
        var full = Wav(Pcm);

        var feed = new Feed();
        var shared = new Handler((_, _) => Task.FromResult(Audio(feed)));
        var cache = new WatchedCache();
        await using (var services = Services(sql, shared, null, new VieNeuSpeechOptions { BaseUrl = "http://vieneu.test" }, cache: cache))
        {
            var first = SpeechAsync(sql, ai, services, user, session, turn);
            await shared.Called.Task.WaitAsync(TimeSpan.FromSeconds(30));
            feed.Send(full[..44]);
            var second = SpeechAsync(sql, ai, services, user, session, turn);
            await cache.SawPending.Task.WaitAsync(TimeSpan.FromSeconds(30));
            feed.Send(full[44..]);
            feed.End();
            var (firstResult, firstHttp) = await first;
            var (secondResult, _) = await second;
            Assert.IsType<EmptyResult>(firstResult);
            Assert.Equal(full, Body(firstHttp));
            var waited = Assert.IsType<FileContentResult>(secondResult).FileContents;
            AssertFixed(waited, 44);
            Assert.Equal(full[44..], waited[44..]);
            Assert.Equal(1, shared.Calls);
        }

        var feeds = new[] { new Feed(), new Feed() };
        var retried = new Handler((call, _) => Task.FromResult(Audio(feeds[call - 1])));
        var watched = new WatchedCache();
        await using (var services = Services(sql, retried, null, new VieNeuSpeechOptions { BaseUrl = "http://vieneu.test" }, cache: watched))
        {
            using var leave = new CancellationTokenSource();
            var first = SpeechAsync(sql, ai, services, user, session, turn, leave.Token);
            await retried.Called.Task.WaitAsync(TimeSpan.FromSeconds(30));
            feeds[0].Send(full[..44]);
            var second = SpeechAsync(sql, ai, services, user, session, turn);
            await watched.SawPending.Task.WaitAsync(TimeSpan.FromSeconds(30));
            leave.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
            feeds[1].Send(full);
            feeds[1].End();
            var (secondResult, secondHttp) = await second.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.IsType<EmptyResult>(secondResult);
            Assert.Equal(full, Body(secondHttp));
            Assert.Equal(2, retried.Calls);
        }
    }

    [SqlFact]
    public async Task PrefetchIsSkippedWhileVieNeuIsUsableAndWarmsGeminiOnlyWhileVieNeuIsPausedOrOff()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var (user, session, turn) = await SeedAsync(sql, "Gemini");
        var noConsent = await SeedAsync(sql, null);
        var turns = new List<Guid> { turn };
        await using (var db = sql.Context())
        {
            for (var n = 2; n <= 4; n++) { var next = new InterviewTurn { SessionId = session, SequenceNumber = n, MainQuestionNumber = n, Question = $"Câu {n}?" }; db.Turns.Add(next); turns.Add(next.Id); }
            await db.SaveChangesAsync();
        }
        var time = new ManualTime();
        var vieNeu = new Handler((_, _) => throw new HttpRequestException(HttpRequestError.ConnectionError, "refused"));
        var gemini = new Handler((_, _) => Task.FromResult(GeminiAudio()));
        var cache = new WatchedCache();
        var ai = new FakeAi("Gemini");
        await using var services = Services(sql, vieNeu, Gemini(sql, gemini, "test-only-credential"), new VieNeuSpeechOptions { BaseUrl = "http://vieneu.test", CooldownSeconds = 30 }, time, cache);

        Assert.IsType<NoContentResult>((await SpeechAsync(sql, ai, services, user, session, turns[0], prefetch: true)).Result);
        var denied = Assert.IsType<ObjectResult>((await SpeechAsync(sql, ai, services, noConsent.User, noConsent.Session, noConsent.Turn, prefetch: true)).Result);
        Assert.Equal(403, denied.StatusCode);
        Assert.Equal((0, 0, 0), (vieNeu.Calls, gemini.Calls, cache.Touched));

        Assert.Equal(GeminiBytes, Assert.IsType<FileContentResult>((await SpeechAsync(sql, ai, services, user, session, turns[0])).Result).FileContents);
        Assert.Equal((1, 1), (vieNeu.Calls, gemini.Calls));
        var (warmed, warmedHttp) = await SpeechAsync(sql, ai, services, user, session, turns[1], prefetch: true);
        Assert.Equal(GeminiBytes, Assert.IsType<FileContentResult>(warmed).FileContents);
        Assert.Equal("gemini", warmedHttp.Response.Headers["X-Speech-Source"].ToString());
        Assert.Equal((1, 2), (vieNeu.Calls, gemini.Calls));

        time.Now += TimeSpan.FromSeconds(31);
        Assert.IsType<NoContentResult>((await SpeechAsync(sql, ai, services, user, session, turns[2], prefetch: true)).Result);
        Assert.Equal((1, 2), (vieNeu.Calls, gemini.Calls));

        await using var off = Services(sql, vieNeu, Gemini(sql, gemini, "test-only-credential"), new VieNeuSpeechOptions());
        Assert.Equal(GeminiBytes, Assert.IsType<FileContentResult>((await SpeechAsync(sql, ai, off, user, session, turns[3], prefetch: true)).Result).FileContents);
        Assert.Equal((1, 3), (vieNeu.Calls, gemini.Calls));
    }

    [SqlFact]
    public async Task ABodySlowerThanTheStartTimeoutStillArrivesWholeOverARealSocket()
    {
        await using var sql = await SqlIntegrationTests.SqlDatabase.CreateAsync();
        var (user, session, turn) = await SeedAsync(sql, "Gemini");
        var full = Wav(Pcm);
        var calls = 0;
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var server = builder.Build();
        server.MapPost("/v1/audio/speech", async (HttpContext http) =>
        {
            Interlocked.Increment(ref calls);
            http.Response.ContentType = "audio/wav";
            foreach (var part in full.Chunk(1500))
            {
                await http.Response.Body.WriteAsync(part);
                await http.Response.Body.FlushAsync();
                await Task.Delay(500);
            }
        });
        await server.StartAsync();
        using var sockets = new SocketsHttpHandler();
        await using var services = Services(sql, sockets, null, new VieNeuSpeechOptions { BaseUrl = server.Urls.Single(), StartTimeoutSeconds = 1 });
        var ai = new FakeAi("Gemini");

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var (first, firstHttp) = await SpeechAsync(sql, ai, services, user, session, turn);
        Assert.InRange(watch.Elapsed, TimeSpan.FromSeconds(1.2), TimeSpan.FromSeconds(30));
        Assert.IsType<EmptyResult>(first);
        Assert.Equal(full, Body(firstHttp));
        var cached = Assert.IsType<FileContentResult>((await SpeechAsync(sql, ai, services, user, session, turn)).Result).FileContents;
        AssertFixed(cached, 44);
        Assert.Equal(full[44..], cached[44..]);
        Assert.Equal(1, calls);
    }

    [Collection(nameof(WavScan))]
    public sealed class WavScan
    {
        [Theory]
        [InlineData(0xFFFFFFF8u)]
        [InlineData(0xFFFFFFF7u)]
        [InlineData(0xFFFFFFFFu)]
        public void AChunkSizeNearFourGigabytesEndsTheWavScanAndLeavesTheAudioUntouched(uint size)
        {
            var chunk = new byte[16];
            "LIST"u8.CopyTo(chunk);
            BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), size);
            "data"u8.CopyTo(chunk.AsSpan(8));
            var audio = Wav(Pcm, chunk);
            var original = audio.ToArray();

            var result = true;
            var scan = new Thread(() => result = VieNeuSpeechService.TryFixWavHeader(audio)) { IsBackground = true };
            bool finished;
            Assert.True(GC.TryStartNoGCRegion(16 << 20));
            try
            {
                scan.Start();
                finished = scan.Join(TimeSpan.FromSeconds(2));
                if (!finished)
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(audio.AsSpan(40), 0);
                    scan.Join(TimeSpan.FromSeconds(2));
                }
            }
            finally
            {
                if (GCSettings.LatencyMode == GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
            }

            Assert.True(finished, "TryFixWavHeader không dừng với chunk có kích thước gần 4 GB.");
            Assert.False(result);
            Assert.Equal(original, audio);
        }
    }

    private static async Task<(string User, Guid Session, Guid Turn)> SeedAsync(SqlIntegrationTests.SqlDatabase sql, string? consent,
        InterviewLanguage language = InterviewLanguage.Vietnamese, string question = "Bạn hãy giới thiệu về dự án gần nhất?")
    {
        var owner = await sql.CreateStudentAsync(consent: consent);
        await using var db = sql.Context();
        var session = new InterviewSession
        {
            StudentId = owner.Id, PositionId = await db.Positions.Select(x => x.Id).FirstAsync(), RubricVersionId = await db.RubricVersions.Select(x => x.Id).FirstAsync(),
            Language = language, AiProvider = consent ?? "Gemini", Status = SessionStatus.InProgress
        };
        var turn = new InterviewTurn { SessionId = session.Id, SequenceNumber = 1, MainQuestionNumber = 1, Question = question };
        db.AddRange(session, turn);
        await db.SaveChangesAsync();
        return (owner.Id, session.Id, turn.Id);
    }

    private static async Task<(IActionResult Result, DefaultHttpContext Http)> SpeechAsync(SqlIntegrationTests.SqlDatabase sql, IAiService ai, IServiceProvider services,
        string user, Guid session, Guid turn, CancellationToken ct = default, bool prefetch = false)
    {
        await using var db = sql.Context();
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user), new Claim(ClaimTypes.Role, Roles.Student)], "Test")),
            RequestServices = services
        };
        http.Response.Body = new MemoryStream();
        if (prefetch) http.Request.Headers["X-Speech-Prefetch"] = "1";
        var controller = new InterviewsController(new InterviewService(db, ai, new DeliveryAnalyticsService(), Options.Create(new GeminiOptions())), db, ai, new AiConsentService(db, ai))
        {
            ControllerContext = new ControllerContext { HttpContext = http, RouteData = new RouteData() }
        };
        return (await controller.Speech(session, turn, ct), http);
    }

    private static ServiceProvider Services(SqlIntegrationTests.SqlDatabase sql, HttpMessageHandler vieNeu, GeminiAiService? gemini, VieNeuSpeechOptions options,
        TimeProvider? time = null, IMemoryCache? cache = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(cache ?? new MemoryCache(new MemoryCacheOptions()));
        services.AddSingleton(new VieNeuSpeechService(new Clients(vieNeu), Options.Create(options), time ?? TimeProvider.System, NullLogger<VieNeuSpeechService>.Instance));
        if (gemini is not null) services.AddSingleton(gemini);
        return services.BuildServiceProvider();
    }

    private static GeminiAiService Gemini(SqlIntegrationTests.SqlDatabase sql, Handler handler, string key) =>
        new(new HttpClient(handler, false), sql.Services.GetRequiredService<DbContextOptions<AppDbContext>>(),
            Options.Create(new GeminiOptions { ApiKey = key, Model = "test-model" }), new AiRequestLimiter(), true);

    private static VieNeuSpeechService Service(Handler handler, VieNeuSpeechOptions options, TimeProvider? time = null) =>
        new(new Clients(handler), Options.Create(options), time ?? TimeProvider.System, NullLogger<VieNeuSpeechService>.Instance);

    private static byte[] Wav(byte[] pcm, byte[]? extraChunk = null)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(uint.MaxValue);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(24000);
        writer.Write(48000);
        writer.Write((short)2);
        writer.Write((short)16);
        if (extraChunk is not null) writer.Write(extraChunk);
        writer.Write("data"u8);
        writer.Write(uint.MaxValue);
        writer.Write(pcm);
        writer.Flush();
        return stream.ToArray();
    }

    private static void AssertFixed(byte[] audio, int dataAt)
    {
        Assert.Equal((uint)(audio.Length - 8), BinaryPrimitives.ReadUInt32LittleEndian(audio.AsSpan(4)));
        Assert.Equal((uint)(audio.Length - dataAt), BinaryPrimitives.ReadUInt32LittleEndian(audio.AsSpan(dataAt - 4)));
    }

    private static (string Voice, string Input, string Format, int Rate) Body(string json)
    {
        using var body = JsonDocument.Parse(json);
        var root = body.RootElement;
        return (root.GetProperty("voice").GetString()!, root.GetProperty("input").GetString()!, root.GetProperty("response_format").GetString()!, root.GetProperty("sample_rate").GetInt32());
    }

    private static byte[] Body(HttpContext http) => ((MemoryStream)http.Response.Body).ToArray();

    private static HttpResponseMessage Audio(byte[] wav) => Audio(new MemoryStream(wav));

    private static HttpResponseMessage Audio(Stream wav) => new(HttpStatusCode.OK) { Content = new StreamContent(wav) { Headers = { ContentType = new("audio/wav") } } };

    private static HttpResponseMessage GeminiAudio() => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(new { steps = new[] { new { content = new[] { new { type = "audio", data = Convert.ToBase64String(GeminiBytes) } } } } }),
            Encoding.UTF8, "application/json")
    };

    private sealed class Handler(Func<int, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        private int calls;
        public int Calls => calls;
        public List<(Uri Uri, string Body)> Requests { get; } = [];
        public TaskCompletionSource Called { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var call = Interlocked.Increment(ref calls);
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (Requests) Requests.Add((request.RequestUri!, body));
            Called.TrySetResult();
            return await answer(call, cancellationToken);
        }
    }

    private sealed class Clients(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, false);
    }

    private sealed class Feed : Stream
    {
        private readonly Channel<byte[]> chunks = Channel.CreateUnbounded<byte[]>();
        private ReadOnlyMemory<byte> rest;
        public void Send(byte[] chunk) => chunks.Writer.TryWrite(chunk);
        public void End(Exception? error = null) => chunks.Writer.TryComplete(error);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (rest.IsEmpty)
            {
                if (!await chunks.Reader.WaitToReadAsync(cancellationToken)) return 0;
                rest = await chunks.Reader.ReadAsync(cancellationToken);
            }
            var count = Math.Min(buffer.Length, rest.Length);
            rest[..count].CopyTo(buffer);
            rest = rest[count..];
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class WatchedCache : IMemoryCache
    {
        private readonly MemoryCache inner = new(new MemoryCacheOptions());
        private int touched;
        public int Touched => touched;
        public TaskCompletionSource SawPending { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool TryGetValue(object key, out object? value)
        {
            Interlocked.Increment(ref touched);
            var found = inner.TryGetValue(key, out value);
            if (value is Task { IsCompleted: false }) SawPending.TrySetResult();
            return found;
        }

        public ICacheEntry CreateEntry(object key) { Interlocked.Increment(ref touched); return inner.CreateEntry(key); }
        public void Remove(object key) { Interlocked.Increment(ref touched); inner.Remove(key); }
        public void Dispose() => inner.Dispose();
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 11, 3, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeAi(string provider) : IAiService
    {
        public string Provider => provider;
        public string Model => "fake";
        public bool IsConfigured => true;
        public Task<T> GenerateAsync<T>(AiRequest request, Func<T, string?> validate, Func<string, Task>? onText = null, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Speech must not generate text.");
    }
}

[CollectionDefinition(nameof(VieNeuSpeechTests.WavScan), DisableParallelization = true)]
public sealed class VieNeuWavScanCollection;
