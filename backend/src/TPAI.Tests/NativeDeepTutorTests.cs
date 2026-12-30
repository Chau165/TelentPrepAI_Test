using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class NativeDeepTutorTests
{
    private const string Topic = "Hàm số y = ax² và đồ thị parabol";
    private const string Objective = "Mô tả đỉnh, trục đối xứng và chiều mở của parabol.";
    private const string Evidence = "Đồ thị là một parabol có đỉnh tại gốc tọa độ và trục đối xứng là trục Oy.";

    private sealed class NoVerifierCalls : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("Unexpected verifier call");
    }

    [Fact]
    public async Task Generation_completion_reports_validation_technical_pending_separately()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var staging = new SourceStagingService(new AcademicStagingOptions { RootPath = root.FullName });
            var flow = new FlowRow(Guid.NewGuid(), Guid.NewGuid(), default, default, null, "Toán", 9, 2026, 0, "[]", default, null, null);
            var source = await staging.StageAsync(new MemoryStream("%PDF-1.7\n%test-content\n"u8.ToArray()),
                "math.pdf", "application/pdf", null, null, flow.OwnerId, default);
            source.FlowId = flow.Id;
            source.KnowledgeBaseName = $"tpai-{source.Id:N}";
            source.Status = "INDEXED";
            source.UpstreamUploadConfirmed = true;
            await staging.SaveAsync(source, default);
            using var http = new HttpClient(new Books(source.KnowledgeBaseName));
            var client = new DeepTutorClient(http, new DeepTutorOptions
                { BaseUrl = "http://deeptutor.local", UsernameEnv = "TPAI_TEST_UNUSED", PasswordEnv = "TPAI_TEST_UNUSED" });
            var validator = new AcademicAutoValidator(new NoVerifierCalls(), new());

            var row = Assert.Single(await BlueprintBook.Generate(flow, [], new(0, source.Id, null, null, null),
                staging, client, client, default, validator));
            Assert.NotEmpty(row.AutomaticValidationDiagnostics);
            var job = Assert.Single(await staging.ListJobsAsync(default));
            Assert.Equal("COMPLETED", job.Status); // Content generation finished; this is not academic approval.
            Assert.Equal("TECHNICAL_PENDING", job.AcademicValidationStatus);
            Assert.False(BlueprintReviewPolicy.Build([row], null, "", null, 2026).CanApprove);
        }
        finally { root.Delete(true); }
    }

    internal sealed class Books(string kb) : HttpMessageHandler
    {
        public int Created, Compiled, Confirmed, Uploads;
        public string KnowledgeBase = kb;
        public string Mode = "ready";
        public string UserIntent = "";
        public bool? AutoCompile;
        public bool ChangeContentOnRepair;
        public bool HasReadPage;
        public int BookReadsAfterPage;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath == "/api/books" && request.Content != null)
            {
                using var body = JsonDocument.Parse(request.Content.ReadAsStringAsync(ct).GetAwaiter().GetResult());
                UserIntent = body.RootElement.GetProperty("user_intent").GetString() ?? "";
            }
            object Reply(string path)
            {
                switch (path)
                {
                    case "/api/books/health" or "/api/knowledge-bases/health": return new { };
                    case "/api/knowledge-bases": Uploads++; return new { };
                    case var progress when progress == $"/api/knowledge-bases/{KnowledgeBase}/progress":
                        return new { status = "completed", documents = new[] { "math.pdf" } };
                    case var readiness when readiness == $"/api/knowledge-bases/{KnowledgeBase}/indexing-readiness":
                        return new { embedding_configured = true };
                    case "/api/books": Created++; return new { id = "bk_a", proposal = new { title = Topic } };
                    case "/api/books/confirm-proposal": Confirmed++; return new { };
                    case "/api/books/confirm-spine":
                        Confirmed++;
                        using (var body = JsonDocument.Parse(request.Content!.ReadAsStringAsync(ct).GetAwaiter().GetResult()))
                            AutoCompile = body.RootElement.GetProperty("auto_compile").GetBoolean();
                        return new { };
                    case "/api/books/bk_a/spine":
                        return new { spine = new { book_id = "bk_a", chapters = new[] {
                            new { id = "ch_a", title = Topic, content_type = "concept",
                                learning_objectives = Mode == "incident-empty-objectives" ? Array.Empty<string>() : new[] { Objective }, page_ids = new[] { "pg_a" } }
                        } } };
                    case "/api/books/bk_a":
                        if (HasReadPage) BookReadsAfterPage++;
                        return new { id = "bk_a", status = "ready",
                            metadata = Mode == "academic-blocked" ||
                                Mode == "blocked-after-ready-check" && BookReadsAfterPage >= 2
                                ? new Dictionary<string, string> { ["academic_status"] = "BLOCKED", ["academic_gate"] = "ACADEMIC_BLOCKED" }
                                : new Dictionary<string, string>() };
                    case "/api/books/bk_a/academic-recheck":
                        return new { ok = true };
                    case "/api/books/compile-page": Compiled++; goto case "/api/books/bk_a/pages/pg_a";
                    case "/api/books/bk_a/pages/pg_a":
                        HasReadPage = true;
                        return new { page = new {
                            id = Mode == "wrong" ? "pg_b" : "pg_a", book_id = "bk_a", chapter_id = "ch_a",
                            title = Topic, status = "ready", content_type = "concept",
                            learning_objectives = Mode is "missing" or "incident-empty-objectives" ? Array.Empty<string>() : new[] { Mode == "unsupported" ? "Mục tiêu ngoài chương" : Objective },
                            blocks = new object[] { new { id="intro", type = "section", status = "ready",
                                payload = new { intro = Evidence + " Khi a dương, parabol mở lên. Khi a âm, parabol mở xuống. Hãy xác định chiều mở khi a bằng hai." +
                                    (ChangeContentOnRepair ? " Phần nội dung mới từ DeepTutor." : "") },
                                source_anchors = new[] { new { kind = "kb", kb_name = Mode == "foreign" ? "tpai-other" : KnowledgeBase,
                                    @ref = Mode == "segment-ref" ? "tpai-document-segment-17" : null,
                                    snippet = Mode == "empty" ? "" : Evidence } }
                            }, new { id="chart", type="figure", status="ready", payload = new {
                                render_type="chartjs", code=new { content="""{"type":"line","data":{"datasets":[{"label":"y=x²","data":[{"x":-2,"y":4},{"x":0,"y":0},{"x":2,"y":4}]}]}}""" } } } }
                        } };
                    default: throw new InvalidOperationException(path);
                }
            }
            if (Mode == "unavailable" && request.RequestUri!.AbsolutePath.EndsWith("/pg_a"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            if (Mode == "missing-after-ready-check" && request.RequestUri!.AbsolutePath == "/api/books/bk_a" &&
                HasReadPage && BookReadsAfterPage >= 1)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = JsonContent.Create(Reply(request.RequestUri!.AbsolutePath)) });
        }
    }

    [Theory]
    [InlineData("wrong")]
    [InlineData("unavailable")]
    [InlineData("segment-ref")]
    public async Task Native_page_requires_evidence_and_resumes_same_book(string mode)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var staging = new SourceStagingService(new AcademicStagingOptions { RootPath = root.FullName });
            var flow = new FlowRow(Guid.NewGuid(), Guid.NewGuid(), default, default, null, "Toán", 9, 2026, 0, "[]", default, null, null);
            var source = await staging.StageAsync(new MemoryStream("%PDF-1.7\n%test-content\n"u8.ToArray()),
                "math.pdf", "application/pdf", null, null, flow.OwnerId, default);
            source.FlowId = flow.Id;
            source.KnowledgeBaseName = $"tpai-{source.Id:N}";
            source.Status = "INDEXED";
            source.UpstreamUploadConfirmed = true;
            await staging.SaveAsync(source, default);
            var books = new Books(source.KnowledgeBaseName) { Mode = mode };
            using var http = new HttpClient(books);
            var client = new DeepTutorClient(http, new DeepTutorOptions { BaseUrl = "http://deeptutor.local", UsernameEnv = "TPAI_TEST_UNUSED", PasswordEnv = "TPAI_TEST_UNUSED" });
            Task<BlueprintLesson[]> Generate() => BlueprintBook.Generate(flow, [], new(0, source.Id, null, null, null),
                staging, client, client, default);

            if (mode == "segment-ref")
            {
                var segmentRefRow = Assert.Single(await Generate());
                Assert.Equal(source.KnowledgeBaseName, segmentRefRow.Kb);
                Assert.Equal("COMPLETED", Assert.Single(await staging.ListJobsAsync(default)).Status);
                return;
            }
            if (mode == "unavailable") await Assert.ThrowsAsync<DeepTutorUpstreamException>(Generate);
            else await Assert.ThrowsAsync<AcademicValidationException>(Generate);
            Assert.Contains("learning_objectives", books.UserIntent, StringComparison.OrdinalIgnoreCase);
            var failed = Assert.Single(await staging.ListJobsAsync(default));
            Assert.Equal("FAILED", failed.Status);
            Assert.Equal("bk_a", failed.ExternalBookId);
            books.Mode = "ready";
            var row = Assert.Single(await Generate());
            Assert.Equal(("", "", "bk_a", "pg_a", source.Id, source.Sha256),
                (row.Domain, row.Topic, row.Book, row.Page, row.SourceId, row.Hash));
            Assert.Equal("UNRESOLVED", row.TaxonomyStatus);
            Assert.Empty(BlueprintBook.SkillsForLesson(row));
            Assert.Equal(Objective, row.Objective);
            Assert.Contains(Evidence, row.Citation);
            Assert.All(BlueprintBook.CitationsForReview(row), c => Assert.Equal("UNVERIFIED", c.Status));
            Assert.Equal((1, 2, 0), (books.Created, books.Confirmed, books.Compiled));
            var completed = Assert.Single(await staging.ListJobsAsync(default));
            Assert.Equal((failed.Id, "COMPLETED", 1), (completed.Id, completed.Status, completed.CreatedDraftUnits));
        }
        finally { root.Delete(true); }
    }

    [Theory]
    [InlineData("missing", "PAGE_OBJECTIVES_MISSING")]
    [InlineData("foreign", "SOURCE_ANCHOR_INVALID")]
    [InlineData("empty", "SOURCE_ANCHOR_INVALID")]
    [InlineData("unsupported", "OBJECTIVE_ALIGNMENT_UNRESOLVED")]
    public async Task Academic_contract_gaps_keep_a_blocked_draft_without_inference(string mode, string issueCode)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var staging = new SourceStagingService(new AcademicStagingOptions { RootPath = root.FullName });
            var flow = new FlowRow(Guid.NewGuid(), Guid.NewGuid(), default, default, null, "Toán", 9, 2026, 0, "[]", default, null, null);
            var source = await staging.StageAsync(new MemoryStream("%PDF-1.7\n%test-content\n"u8.ToArray()),
                "math.pdf", "application/pdf", null, null, flow.OwnerId, default);
            source.FlowId = flow.Id;
            source.KnowledgeBaseName = $"tpai-{source.Id:N}";
            source.Status = "INDEXED";
            source.UpstreamUploadConfirmed = true;
            await staging.SaveAsync(source, default);
            var books = new Books(source.KnowledgeBaseName) { Mode = mode };
            using var http = new HttpClient(books);
            var client = new DeepTutorClient(http, new DeepTutorOptions { BaseUrl = "http://deeptutor.local", UsernameEnv = "TPAI_TEST_UNUSED", PasswordEnv = "TPAI_TEST_UNUSED" });

            var row = Assert.Single(await BlueprintBook.Generate(flow, [], new(0, source.Id, null, null, null), staging, client, client, default));

            Assert.Contains(row.ContractIssues, issue => issue.Code == issueCode);
            Assert.Equal("BLOCKED", row.Quality!.State);
            Assert.False(books.AutoCompile);
            Assert.Equal(0, books.Compiled);
            Assert.Equal("COMPLETED", Assert.Single(await staging.ListJobsAsync(default)).Status);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task Academically_blocked_book_is_not_ingested_into_talentprep()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var staging = new SourceStagingService(new AcademicStagingOptions { RootPath = root.FullName });
            var flow = new FlowRow(Guid.NewGuid(), Guid.NewGuid(), default, default, null, "Toán", 9, 2026, 0, "[]", default, null, null);
            var source = await staging.StageAsync(new MemoryStream("%PDF-1.7\n%test-content\n"u8.ToArray()),
                "math.pdf", "application/pdf", null, null, flow.OwnerId, default);
            source.FlowId = flow.Id;
            source.KnowledgeBaseName = $"tpai-{source.Id:N}";
            source.Status = "INDEXED";
            source.UpstreamUploadConfirmed = true;
            await staging.SaveAsync(source, default);
            var books = new Books(source.KnowledgeBaseName) { Mode = "academic-blocked" };
            using var http = new HttpClient(books);
            var client = new DeepTutorClient(http, new DeepTutorOptions { BaseUrl = "http://deeptutor.local", UsernameEnv = "TPAI_TEST_UNUSED", PasswordEnv = "TPAI_TEST_UNUSED" });

            var ex = await Assert.ThrowsAsync<AcademicValidationException>(() =>
                BlueprintBook.Generate(flow, [], new(0, source.Id, null, null, null), staging, client, client, default));
            Assert.Contains("ACADEMIC_BLOCKED", ex.Message);
        }
        finally { root.Delete(true); }
    }

    [Theory]
    [InlineData("blocked-after-ready-check", "ACADEMIC_VALIDATION", "ACADEMIC_BLOCKED")]
    [InlineData("missing-after-ready-check", "TRANSIENT_PROVIDER", "Không đọc được trạng thái học thuật")]
    public async Task Final_book_gate_is_checked_after_validation_and_before_returning_lessons(
        string mode, string failureKind, string expected)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var staging = new SourceStagingService(new AcademicStagingOptions { RootPath = root.FullName });
            var flow = new FlowRow(Guid.NewGuid(), Guid.NewGuid(), default, default, null, "Toán", 9, 2026, 0, "[]", default, null, null);
            var source = await staging.StageAsync(new MemoryStream("%PDF-1.7\n%test-content\n"u8.ToArray()),
                "math.pdf", "application/pdf", null, null, flow.OwnerId, default);
            source.FlowId = flow.Id;
            source.KnowledgeBaseName = $"tpai-{source.Id:N}";
            source.Status = "INDEXED";
            source.UpstreamUploadConfirmed = true;
            await staging.SaveAsync(source, default);
            var books = new Books(source.KnowledgeBaseName) { Mode = mode };
            using var http = new HttpClient(books);
            var client = new DeepTutorClient(http, new DeepTutorOptions
                { BaseUrl = "http://deeptutor.local", UsernameEnv = "TPAI_TEST_UNUSED", PasswordEnv = "TPAI_TEST_UNUSED" });
            var validator = new AcademicAutoValidator(new NoVerifierCalls(), new());
            Task<BlueprintLesson[]> Generate() => BlueprintBook.Generate(flow, [], new(0, source.Id, null, null, null),
                staging, client, client, default, validator);

            var error = await Assert.ThrowsAnyAsync<AcademicValidationException>(Generate);
            Assert.Contains(expected, error.Message);
            var failed = Assert.Single(await staging.ListJobsAsync(default));
            Assert.Equal("FAILED", failed.Status);
            Assert.Equal(failureKind, failed.LastFailureKind);
            Assert.Single(failed.BlueprintPageCheckpoints);

            books.Mode = "ready";
            Assert.Single(await Generate());
            var recovered = Assert.Single(await staging.ListJobsAsync(default));
            Assert.Equal(failed.Id, recovered.Id);
            Assert.Equal("COMPLETED", recovered.Status);
            Assert.Equal(1, books.Created);
            Assert.Equal(0, books.Compiled);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task Incident_empty_objectives_keep_content_as_blocked_review_draft()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var staging = new SourceStagingService(new AcademicStagingOptions { RootPath = root.FullName });
            var flow = new FlowRow(Guid.NewGuid(), Guid.NewGuid(), default, default, null, "Toán", 9, 2026, 0, "[]", default, null, null);
            var source = await staging.StageAsync(new MemoryStream("%PDF-1.7\n%test-content\n"u8.ToArray()),
                "math.pdf", "application/pdf", null, null, flow.OwnerId, default);
            source.FlowId = flow.Id;
            source.KnowledgeBaseName = $"tpai-{source.Id:N}";
            source.Status = "INDEXED";
            source.UpstreamUploadConfirmed = true;
            await staging.SaveAsync(source, default);
            var books = new Books(source.KnowledgeBaseName) { Mode = "incident-empty-objectives" };
            using var http = new HttpClient(books);
            var client = new DeepTutorClient(http, new DeepTutorOptions { BaseUrl = "http://deeptutor.local", UsernameEnv = "TPAI_TEST_UNUSED", PasswordEnv = "TPAI_TEST_UNUSED" });

            var rows = await BlueprintBook.Generate(flow, [], new(0, source.Id, null, null, null), staging, client, client, default);
            var row = Assert.Single(rows);

            Assert.Equal("UNRESOLVED", row.TaxonomyStatus);
            Assert.Empty(row.Objective);
            Assert.Contains(row.Quality!.Issues, issue => issue.Code == "PAGE_OBJECTIVES_MISSING");
            Assert.Contains(row.Quality.Issues, issue => issue.Code == "CHAPTER_OBJECTIVES_MISSING");
            Assert.Equal("BLOCKED", row.Quality.State);
            Assert.False(books.AutoCompile);
            Assert.Equal(0, books.Compiled);
            var job = Assert.Single(await staging.ListJobsAsync(default));
            Assert.Equal(("COMPLETED", 1), (job.Status, job.CreatedDraftUnits));

            books.Mode = "ready";
            books.ChangeContentOnRepair = true;
            var repairedFlow = flow with { Revision = 1 };
            await Assert.ThrowsAsync<AcademicValidationException>(() => BlueprintBook.Generate(repairedFlow,
                [row with { Locked = true }],
                new(1, source.Id, null, null, null, "REPAIR_METADATA", GenerationJobId: job.Id),
                staging, client, client, default));
            Assert.Equal("COMPLETED", Assert.Single(await staging.ListJobsAsync(default)).Status);
            var repaired = Assert.Single(await BlueprintBook.Generate(repairedFlow, rows,
                new(1, source.Id, null, null, null, "REPAIR_METADATA", GenerationJobId: job.Id), staging, client, client, default));
            Assert.Equal(row.Id, repaired.Id);
            Assert.Equal(row.Body, repaired.Body);
            Assert.DoesNotContain(repaired.ContractIssues, issue => issue.Code is "PAGE_OBJECTIVES_MISSING" or "CHAPTER_OBJECTIVES_MISSING");
            Assert.NotEqual(row.DeepTutorProvenance!.PageResponseSha256, repaired.DeepTutorProvenance!.PageResponseSha256);
            Assert.Equal(row.DeepTutorProvenance.PageResponseSha256, repaired.DeepTutorProvenance.ContentPageResponseSha256);
            var updatedJob = Assert.Single(await staging.ListJobsAsync(default));
            Assert.Equal(job.Id, updatedJob.Id);
            Assert.Equal(2, Assert.Single(updatedJob.BlueprintPageCheckpoints).BlueprintRevision);
            Assert.Equal(row.Body, Assert.Single(updatedJob.BlueprintPageCheckpoints).Lesson.Body);
        }
        finally { root.Delete(true); }
    }
}
