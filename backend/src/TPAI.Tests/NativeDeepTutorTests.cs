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

    internal sealed class Books(string kb) : HttpMessageHandler
    {
        public int Created, Compiled, Confirmed, Uploads;
        public string KnowledgeBase = kb;
        public string Mode = "ready";
        public string UserIntent = "";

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
                    case "/api/books/confirm-proposal" or "/api/books/confirm-spine": Confirmed++; return new { };
                    case "/api/books/bk_a/spine":
                        return new { spine = new { book_id = "bk_a", chapters = new[] {
                            new { id = "ch_a", title = Topic, content_type = "concept",
                                learning_objectives = new[] { Objective }, page_ids = new[] { "pg_a" } }
                        } } };
                    case "/api/books/compile-page": Compiled++; goto case "/api/books/bk_a/pages/pg_a";
                    case "/api/books/bk_a/pages/pg_a":
                        return new { page = new {
                            id = Mode == "wrong" ? "pg_b" : "pg_a", book_id = "bk_a", chapter_id = "ch_a",
                            title = Topic, status = "ready", content_type = "concept",
                            learning_objectives = Mode == "missing" ? Array.Empty<string>() : new[] { Mode == "unsupported" ? "Mục tiêu ngoài chương" : Objective },
                            blocks = new object[] { new { id="intro", type = "section", status = "ready",
                                payload = new { intro = Evidence + " Khi a dương, parabol mở lên. Khi a âm, parabol mở xuống. Hãy xác định chiều mở khi a bằng hai." },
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
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = JsonContent.Create(Reply(request.RequestUri!.AbsolutePath)) });
        }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("foreign")]
    [InlineData("wrong")]
    [InlineData("empty")]
    [InlineData("unsupported")]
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
}
