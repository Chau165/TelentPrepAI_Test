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
        var error = await Assert.ThrowsAnyAsync<AcademicValidationException>(() => Run());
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
        await Assert.ThrowsAnyAsync<AcademicValidationException>(() => Run());
        Assert.Equal("TRANSIENT_PROVIDER", Job().LastFailureKind);
        engine.BookStatus = "ready";
        Assert.Single(await Run());
        Assert.Equal(1, engine.Compiles);
        Assert.Equal(1, engine.Creates);
    }

    [Fact]
    public async Task Resume_checkpoint_keeps_completed_page_and_reuses_stable_lesson_id()
    {
        engine.TwoPages = true;
        engine.Failure = "rate_limit";
        engine.FailingPage = "page2";
        engine.BookStatus = "ready";

        await Assert.ThrowsAnyAsync<AcademicValidationException>(() => Run());
        var checkpointed = Job();
        Assert.Equal(1, checkpointed.CreatedDraftUnits);
        Assert.Equal("page", Assert.Single(checkpointed.BlueprintPageCheckpoints).PageId);
        var stableId = Assert.Single(checkpointed.BlueprintPageCheckpoints).Lesson.Id;

        engine.Failure = null;
        edit = edit! with { GenerationMode = "RESUME_CHECKPOINT" };
        var resumed = await Run();

        Assert.Equal(2, resumed.Length);
        Assert.Equal(stableId, resumed.Single(row => row.Page == "page").Id);
        Assert.Equal(1, engine.PageReads["page"]);
        Assert.Equal(2, engine.PageReads["page2"]);
        Assert.Equal(1, engine.Creates);
        Assert.Equal(2, Job().CreatedDraftUnits);
    }

    [Fact]
    public async Task Paused_book_is_not_restarted()
    {
        engine.States.Enqueue("pending");
        engine.BookStatus = "paused";
        await Assert.ThrowsAnyAsync<AcademicValidationException>(() => Run());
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
        await Assert.ThrowsAnyAsync<AcademicValidationException>(() => Run());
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

    [Fact]
    public async Task Two_stage_spine_lifecycle_confirms_with_auto_compile_false_maps_prerequisite_ids_and_reconciles()
    {
        engine.SimulateTwoStageSpine = true;
        engine.BookStatus = "spine_ready";
        engine.Failure = "rate_limit";
        engine.FailingPage = "pg_1";
        engine.States = new(["partial"]);

        await Assert.ThrowsAnyAsync<AcademicValidationException>(() => Run());
        Assert.Equal(1, engine.ConfirmSpineCalls);
        Assert.False(engine.LastAutoCompile);
        Assert.Equal("COMPILING_PAGES", Job().Stage);

        engine.Failure = null;
        var lessons = await Run();
        Assert.Equal(1, engine.ConfirmSpineCalls);
        Assert.Equal(2, lessons.Length);
        Assert.Equal("COMPLETED", Job().Status);
        var ch1Lesson = lessons.Single(l => l.Page == "pg_1");
        var ch2Lesson = lessons.Single(l => l.Page == "pg_2");
        Assert.Contains(ch1Lesson.Id, ch2Lesson.Requires);
    }

    [Fact]
    public async Task Contract_failure_preserves_code_and_stage_in_job_manifest()
    {
        engine.OverviewOnlySpine = true;
        var ex = await Assert.ThrowsAsync<DeepTutorContractException>(() => Run());
        Assert.Equal("SPINE_CHAPTER_MISSING", ex.Code);
        var job = Job();
        Assert.Equal("FAILED", job.Status);
        Assert.Equal("ACADEMIC_VALIDATION", job.LastFailureKind);
        Assert.Equal("SPINE_CHAPTER_MISSING", job.LastErrorCode);
        Assert.Equal("PROPOSAL_CONFIRMED", job.LastOperation);
        Assert.StartsWith("[SPINE_CHAPTER_MISSING]", job.LastError);
    }

    [Fact]
    public async Task Upstream_json_error_preserves_operation_status_code_and_safe_diagnostic()
    {
        engine.SimulateTwoStageSpine = true;
        engine.ConfirmSpineError = (HttpStatusCode.UnprocessableEntity,
            JsonSerializer.Serialize(new { detail = "cycle detected in spine", code = "DAG_CYCLE" }));
        var ex = await Assert.ThrowsAsync<DeepTutorUpstreamException>(() => Run());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ex.StatusCode);
        Assert.Equal("POST /api/books/confirm-spine", ex.Operation);
        Assert.Equal("DAG_CYCLE", ex.UpstreamCode);
        Assert.Equal("cycle detected in spine", ex.SafeDiagnostic);
        var job = Job();
        Assert.Equal(422, job.LastHttpStatus);
        Assert.Equal("POST /api/books/confirm-spine", job.LastOperation);
        Assert.Equal("DAG_CYCLE", job.LastErrorCode);
        Assert.Contains("HTTP 422", job.LastError);
        Assert.Contains("POST /api/books/confirm-spine", job.LastError);
        Assert.Contains("Chi tiết: cycle detected in spine", job.LastError);
    }

    [Fact]
    public async Task Confirm_proposal_422_surfaces_safe_string_and_array_diagnostics()
    {
        engine.ConfirmProposalError = (HttpStatusCode.UnprocessableEntity,
            JsonSerializer.Serialize(new { detail = "Chapter cycle: ch_a -> ch_b -> ch_a" }));
        var ex1 = await Assert.ThrowsAsync<DeepTutorUpstreamException>(() => Run());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ex1.StatusCode);
        Assert.Equal("POST /api/books/confirm-proposal", ex1.Operation);
        Assert.Equal("Chapter cycle: ch_a -> ch_b -> ch_a", ex1.SafeDiagnostic);
        var job1 = Job();
        Assert.Equal(422, job1.LastHttpStatus);
        Assert.Contains("POST /api/books/confirm-proposal", job1.LastError);
        Assert.Contains("Chi tiết: Chapter cycle: ch_a -> ch_b -> ch_a", job1.LastError);

        engine.ConfirmProposalError = (HttpStatusCode.UnprocessableEntity,
            JsonSerializer.Serialize(new
            {
                detail = new[]
                {
                    new { loc = new object[] { "body", "proposal", "title" }, msg = "Field required", type = "missing" }
                }
            }));
        var ex2 = await Assert.ThrowsAsync<DeepTutorUpstreamException>(() => Run());
        Assert.Equal("body.proposal.title: Field required", ex2.SafeDiagnostic);
        Assert.Contains("Chi tiết: body.proposal.title: Field required", Job().LastError);

        // 500 internal details must remain withheld from user-facing LastError.
        engine.ConfirmProposalError = (HttpStatusCode.InternalServerError,
            JsonSerializer.Serialize(new { detail = "internal traceback secret" }));
        await Assert.ThrowsAsync<DeepTutorUpstreamException>(() => Run());
        Assert.DoesNotContain("internal traceback secret", Job().LastError);
    }

    [Fact]
    public async Task Invalid_chapter_prerequisite_fails_before_any_page_compilation()
    {
        engine.InvalidPrereqSpine = true;
        var ex = await Assert.ThrowsAsync<DeepTutorContractException>(() => Run());
        Assert.Equal("CHAPTER_PREREQUISITE_MISSING", ex.Code);
        Assert.Empty(engine.PageReads);
        Assert.Equal(0, engine.Compiles);
        var job = Job();
        Assert.Equal("FAILED", job.Status);
        Assert.Equal("ACADEMIC_VALIDATION", job.LastFailureKind);
        Assert.Equal("CHAPTER_PREREQUISITE_MISSING", job.LastErrorCode);
        Assert.StartsWith("[CHAPTER_PREREQUISITE_MISSING]", job.LastError);
    }

    [Fact]
    public async Task Covers_alias_prerequisite_resolves_deterministically_during_generation()
    {
        engine.CoversAliasSpine = true;
        var lessons = await Run();
        Assert.Equal(2, lessons.Length);
        var ch1 = lessons.Single(l => l.Page == "pg_1");
        var ch2 = lessons.Single(l => l.Page == "pg_2");
        Assert.Contains(ch1.Id, ch2.Requires);
        Assert.Equal("COMPLETED", Job().Status);
    }

    private sealed class Engine : HttpMessageHandler
    {
        public Queue<string> States = new();
        public string? Failure;
        public string BookStatus = "compiling";
        public CancellationTokenSource? Cancel;
        public int Creates, Compiles, ConfirmSpineCalls;
        public bool? LastAutoCompile;
        public int TimeoutSeconds = 30;
        public HttpStatusCode? PageError;
        public bool TwoPages;
        public bool SimulateTwoStageSpine;
        public bool OverviewOnlySpine;
        public bool InvalidPrereqSpine;
        public bool CoversAliasSpine;
        public (HttpStatusCode Status, string Body)? ConfirmProposalError;
        public (HttpStatusCode Status, string Body)? ConfirmSpineError;
        public string? FailingPage;
        public Dictionary<string, int> PageReads = new(StringComparer.Ordinal);
        private bool spineConfirmed;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var route = request.RequestUri!.Segments.Last();
            if (route == "page" && PageError is { } code)
                return new HttpResponseMessage(code) { Content = new StringContent("private") };
            if (route == "confirm-proposal" && ConfirmProposalError is { } proposalErr)
                return new HttpResponseMessage(proposalErr.Status) { Content = new StringContent(proposalErr.Body, System.Text.Encoding.UTF8, "application/json") };
            if (route == "confirm-spine")
            {
                ConfirmSpineCalls++;
                if (request.Content != null)
                {
                    using var doc = JsonDocument.Parse(await request.Content.ReadAsStringAsync(ct));
                    if (doc.RootElement.TryGetProperty("auto_compile", out var ac))
                        LastAutoCompile = ac.GetBoolean();
                }
                if (ConfirmSpineError is { } err)
                    return new HttpResponseMessage(err.Status) { Content = new StringContent(err.Body, System.Text.Encoding.UTF8, "application/json") };
                if (SimulateTwoStageSpine)
                {
                    spineConfirmed = true;
                    BookStatus = "compiling";
                }
            }
            if (route == "book") Cancel?.Cancel();
            if (route == "compile-page") Failure = null;
            object result = route switch
            {
                "health" or "confirm-proposal" or "confirm-spine" => new { },
                "books" => new { id = "book", proposal = new { count = ++Creates } },
                "book" => new { book = new { status = BookStatus, proposal = new { count = Creates } }, generation = new { working = BookStatus == "compiling" } },
                "spine" when OverviewOnlySpine => new { spine = new { book_id = "book", chapters = new[] { new { id = "ch_0", title = "Hướng dẫn", content_type = "overview", page_ids = Array.Empty<string>() } } } },
                "spine" when InvalidPrereqSpine => new
                {
                    spine = new
                    {
                        book_id = "book",
                        chapters = new object[]
                        {
                            new { id = "ch1", title = "Phương trình bậc hai", content_type = "concept", page_ids = new[] { "pg_1" }, prerequisites = Array.Empty<string>(), covers = new[] { "pt_bac_hai" } },
                            new { id = "ch2", title = "Hệ thức Vi-ét", content_type = "concept", page_ids = new[] { "pg_2" }, prerequisites = new[] { "khong_ton_tai" }, covers = new[] { "he_thuc_viet" } }
                        }
                    }
                },
                "spine" when CoversAliasSpine => new
                {
                    spine = new
                    {
                        book_id = "book",
                        chapters = new object[]
                        {
                            new { id = "ch1", title = "Phương trình bậc hai một ẩn", content_type = "derivation", page_ids = new[] { "pg_1" }, prerequisites = Array.Empty<string>(), prerequisite_ids = Array.Empty<string>(), covers = new[] { "phuong_trinh_bac_hai" } },
                            new { id = "ch2", title = "Hệ thức Vi-ét", content_type = "derivation", page_ids = new[] { "pg_2" }, prerequisites = new[] { "phuong_trinh_bac_hai" }, prerequisite_ids = Array.Empty<string>(), covers = new[] { "he_thuc_viet" } }
                        }
                    }
                },
                "spine" when SimulateTwoStageSpine && !spineConfirmed => new
                {
                    spine = new
                    {
                        book_id = "book",
                        chapters = new object[]
                        {
                            new { id = "ch1", title = "Phương trình bậc hai", content_type = "concept", page_ids = Array.Empty<string>(), prerequisites = Array.Empty<string>(), prerequisite_ids = Array.Empty<string>() },
                            new { id = "ch2", title = "Hệ thức Vi-ét", content_type = "concept", page_ids = Array.Empty<string>(), prerequisites = Array.Empty<string>(), prerequisite_ids = new[] { "ch1" } }
                        }
                    }
                },
                "spine" when SimulateTwoStageSpine && spineConfirmed => new
                {
                    spine = new
                    {
                        book_id = "book",
                        chapters = new object[]
                        {
                            new { id = "ch0", title = "Hướng dẫn", content_type = "overview", page_ids = new[] { "pg_0" }, prerequisites = Array.Empty<string>(), prerequisite_ids = Array.Empty<string>() },
                            new { id = "ch1", title = "Phương trình bậc hai", content_type = "concept", page_ids = new[] { "pg_1" }, prerequisites = Array.Empty<string>(), prerequisite_ids = Array.Empty<string>() },
                            new { id = "ch2", title = "Hệ thức Vi-ét", content_type = "concept", page_ids = new[] { "pg_2" }, prerequisites = Array.Empty<string>(), prerequisite_ids = new[] { "ch1" } }
                        }
                    }
                },
                "spine" => new { spine = new { chapters = new[] { new { id = "ch", title = "Đại số", page_ids = TwoPages ? new[] { "page", "page2" } : new[] { "page" } } } } },
                "compile-page" => new { count = ++Compiles },
                var page when page.StartsWith("page", StringComparison.Ordinal) || page.StartsWith("pg_", StringComparison.Ordinal) => new { page = Page(page) },
                _ => throw new InvalidOperationException($"Unexpected route: {route}")
            };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(result) };

            object Page(string page)
            {
                PageReads[page] = PageReads.GetValueOrDefault(page) + 1;
                var failed = Failure != null && (FailingPage == null || page == FailingPage);
                var chapterId = (SimulateTwoStageSpine || CoversAliasSpine || InvalidPrereqSpine) ? (page == "pg_2" ? "ch2" : "ch1") : "ch";
                return new
                {
                    id = page, chapter_id = chapterId, book_id = "book", title = "Hàm số",
                    status = States.TryDequeue(out var state) ? state : failed ? "partial" : "ready",
                    domain = "Toán", topic = "Đại số", skills = new[] { new { name = "Vẽ", objectives = new[] { "Vẽ đồ thị" } } },
                    blocks = new[] { new { id = "block", status = failed ? "error" : "ready",
                        error = failed ? "private" : "", metadata = new { failure = failed ? new { kind = Failure } : null },
                        payload = new { text = new string('a', 250) } } }
                };
            }
        }
    }
}
