using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class PageRecoveryTests : IDisposable
{
    private readonly SourceStagingService staging = new(new AcademicStagingOptions
        { RootPath = Directory.CreateTempSubdirectory("tpai-pages-").FullName });
    private readonly FlowRow flow = new(Guid.NewGuid(), Guid.NewGuid(), default, default, null, "Toán", 9, 2026, 0, "", default, null, null);
    private readonly Engine engine = new();
    private BlueprintEdit? edit;

    public void Dispose() => Directory.Delete(staging.RootPath, true);

    private async Task<BlueprintLesson[]> Run(CancellationToken ct = default)
    {
        if (edit == null)
        {
            var source = await staging.StageAsync(new MemoryStream("Toán"u8.ToArray()), "lesson.txt", "text/plain", null, null, flow.OwnerId, ct);
            source.FlowId = flow.Id;
            source.Status = "INDEXED";
            source.UpstreamUploadConfirmed = true;
            source.KnowledgeBaseName = $"tpai-{source.Id:N}";
            await staging.SaveAsync(source, ct);
            edit = new(0, source.Id, null, null, null);
        }
        using var http = new HttpClient(engine, false);
        var ai = new DeepTutorClient(http, new DeepTutorOptions { BaseUrl = "http://test.invalid", UsernameEnv = "TPAI_UNUSED_TEST_USERNAME", GenerationTimeoutSeconds = engine.TimeoutSeconds });
        return await BlueprintBook.Generate(flow, [], edit, staging, ai, ai, ct);
    }

    private GenerationJobManifest Job() => JsonSerializer.Deserialize<GenerationJobManifest>(
        File.ReadAllText(Directory.GetFiles(Path.Combine(staging.RootPath, "generation-jobs"), "*.json").Single()))!;

    [Fact]
    public async Task Waits_for_auto_compile_without_duplicate_posts()
    {
        engine.States = new(["pending", "planning", "generating", "ready"]);
        Assert.Single(await Run());
        Assert.Equal("COMPLETED", Job().Status);
        Assert.Equal(0, engine.Compiles);
    }

    [Theory]
    [InlineData("partial", "rate_limit", "giới hạn")]
    [InlineData("error", "timeout", "quá thời gian")]
    [InlineData("partial", "json_parse", "nội dung")]
    [InlineData("ready", "provider_error", "nhà cung cấp")]
    public async Task Rejects_failed_blocks_and_recovers_same_job(string status, string failure, string expected)
    {
        engine.States.Enqueue(status);
        engine.Failure = failure;
        var error = await Assert.ThrowsAsync<AcademicValidationException>(() => Run());
        Assert.Contains(expected, error.Message);
        var job = Job();
        Assert.Equal("FAILED", job.Status);
        Assert.DoesNotContain("private", job.LastError);
        Assert.Equal(0, job.CreatedDraftUnits);
        engine.Failure = null;
        Assert.Single(await Run());
        Assert.Equal(job.Id, Job().Id);
        Assert.Equal("book", Job().ExternalBookId);
        Assert.Equal("page", Assert.Single(Job().PageIds));
        Assert.Equal(1, engine.Creates);
        Assert.Equal(0, engine.Compiles);
    }

    [Fact]
    public async Task Explicit_retry_compiles_once_when_provider_recovers()
    {
        engine.Failure = "rate_limit";
        engine.States = new(["partial", "partial", "ready"]);
        await Assert.ThrowsAsync<AcademicValidationException>(() => Run());
        engine.BookStatus = "ready";
        Assert.Single(await Run());
        Assert.Equal(1, engine.Compiles);
        Assert.Equal(1, engine.Creates);
    }

    [Fact]
    public async Task Paused_book_is_not_restarted()
    {
        engine.States.Enqueue("pending");
        engine.BookStatus = "paused";
        await Assert.ThrowsAsync<AcademicValidationException>(() => Run());
        Assert.Contains("đã dừng", Job().LastError);
        Assert.Equal(0, engine.Compiles);
    }

    [Fact]
    public async Task Cancellation_stops_polling_and_preserves_book()
    {
        using var cancel = new CancellationTokenSource();
        engine.Cancel = cancel;
        engine.States.Enqueue("generating");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(cancel.Token));
        Assert.Equal("book", Job().ExternalBookId);
        Assert.Equal("FAILED", Job().Status);
        Assert.Equal(0, engine.Compiles);
    }

    [Fact]
    public async Task Deadline_expires_without_recompiling_active_page()
    {
        engine.TimeoutSeconds = 1;
        engine.States.Enqueue("generating");
        await Assert.ThrowsAsync<AcademicValidationException>(() => Run());
        Assert.Contains("Quá thời gian", Job().LastError);
        Assert.Equal(0, engine.Compiles);
        Assert.Single(await Run());
        Assert.Equal(1, engine.Creates);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "xác thực")]
    [InlineData(HttpStatusCode.TooManyRequests, "giới hạn")]
    public async Task Http_failures_do_not_expose_response(HttpStatusCode code, string expected)
    {
        engine.PageError = code;
        var error = await Assert.ThrowsAsync<DeepTutorUpstreamException>(() => Run());
        Assert.DoesNotContain("private", error.Message);
        Assert.Contains(expected, Job().LastError);
        Assert.Equal(0, engine.Compiles);
    }

    private sealed class Engine : HttpMessageHandler
    {
        public Queue<string> States = new();
        public string? Failure;
        public string BookStatus = "compiling";
        public CancellationTokenSource? Cancel;
        public int Creates, Compiles;
        public int TimeoutSeconds = 30;
        public HttpStatusCode? PageError;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var route = request.RequestUri!.Segments.Last();
            if (route == "page" && PageError is { } code)
                return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent("private") });
            if (route == "book") Cancel?.Cancel();
            if (route == "compile-page") Failure = null;
            object result = route switch
            {
                "health" or "confirm-proposal" or "confirm-spine" => new { },
                "books" => new { id = "book", proposal = new { count = ++Creates } },
                "book" => new { book = new { status = BookStatus }, generation = new { working = BookStatus == "compiling" } },
                "spine" => new { spine = new { chapters = new[] { new { id = "ch", title = "Đại số", page_ids = new[] { "page" } } } } },
                "compile-page" => new { count = ++Compiles },
                "page" => new { page = new {
                    id = "page", chapter_id = "ch", book_id = "book", title = "Hàm số",
                    status = States.TryDequeue(out var state) ? state : "ready",
                    domain = "Toán", topic = "Đại số", skills = new[] { new { name = "Vẽ", objectives = new[] { "Vẽ đồ thị" } } },
                    blocks = new[] { new { id = "block", status = Failure == null ? "ready" : "error",
                        error = Failure == null ? "" : "private", metadata = new { failure = Failure == null ? null : new { kind = Failure } },
                        payload = new { text = new string('a', 250) } } }
                } },
                _ => throw new InvalidOperationException()
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(result) });
        }
    }
}
