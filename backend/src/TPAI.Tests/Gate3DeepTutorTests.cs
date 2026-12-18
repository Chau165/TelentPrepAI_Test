using System.Net;
using System.Text;
using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

/// <summary>
/// Gate 3 TDD tests. HTTP-handler tests are unit tests with fakes (labeled as such);
/// live DeepTutor acceptance is verified separately against the real service.
/// </summary>
public sealed class Gate3DeepTutorTests
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    // ---------- D1: health/readiness semantics ----------

    [Theory]
    [InlineData(200, "{\"status\":\"ok\"}", true)]
    [InlineData(401, "{\"detail\":\"unauthorized\"}", false)]
    [InlineData(403, "{\"detail\":\"forbidden\"}", false)]
    [InlineData(404, "{\"detail\":\"not found\"}", false)]
    [InlineData(500, "{\"detail\":\"boom\"}", false)]
    [InlineData(200, "<html><body>not json</body></html>", false)]
    public async Task Health_OnlyHealthyWhen2xxAndJsonObject(int status, string body, bool expectedHealthy)
    {
        var http = new HttpClient(new StubHandler(_ => new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(body, Encoding.UTF8, status == 200 && body.StartsWith('{') ? "application/json" : "text/html")
        }));
        var client = new DeepTutorClient(http, new DeepTutorOptions { BaseUrl = "http://deeptutor.local" });
        var health = await client.GetKnowledgeHealthAsync(CancellationToken.None);
        Assert.Equal(expectedHealthy, health.Healthy);
        if (!expectedHealthy) Assert.False(health.Reachable && health.Healthy);
    }

    [Fact]
    public void ClientConstructor_DisablesHttpClientTimeout_PerOperationTokensGovern()
    {
        // Regression: HttpClient's default 100s timeout cut a ~97s confirm-proposal call during the live E2E.
        var http = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
        _ = new DeepTutorClient(http, new DeepTutorOptions());
        Assert.Equal(Timeout.InfiniteTimeSpan, http.Timeout);
    }

    [Fact]
    public async Task Health_Unreachable_IsNotHealthy()
    {
        var http = new HttpClient(new ThrowingHandler());
        var client = new DeepTutorClient(http, new DeepTutorOptions { BaseUrl = "http://deeptutor.local" });
        var health = await client.GetBooksHealthAsync(CancellationToken.None);
        Assert.False(health.Reachable);
        Assert.False(health.Healthy);
    }

    [Fact]
    public async Task Indexing_MissingBaseUrl_FailsAsConfigurationErrorBeforeSending()
    {
        var requestCount = 0;
        var http = new HttpClient(new StubHandler(_ =>
        {
            requestCount++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        var client = new DeepTutorClient(http, new DeepTutorOptions());
        var filePath = Path.GetTempFileName();

        try
        {
            var error = await Record.ExceptionAsync(() => client.CreateAndUploadAsync(
                "tpai-test", filePath, "test.pdf", CancellationToken.None));

            Assert.IsAssignableFrom<HttpRequestException>(error);
            Assert.Contains("DeepTutor:BaseUrl", error!.Message, StringComparison.Ordinal);
            Assert.Equal(0, requestCount);
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public async Task NineRouterReadiness_DoesNotExposeConfiguredProviderUrl()
    {
        const string secret = "unit-test-ninerouter-key";
        const string providerUrl = "https://private-provider.example.test/v1";
        var previous = Environment.GetEnvironmentVariable("TPAI_TEST_NINEROUTER_KEY");
        Environment.SetEnvironmentVariable("TPAI_TEST_NINEROUTER_KEY", secret);
        try
        {
            var httpFactory = new StubHttpClientFactory(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"data\":[{\"id\":\"combo-model\"}]}", Encoding.UTF8, "application/json")
            }));
            var checker = new NineRouterReadinessChecker(httpFactory, new NineRouterOptions
            {
                BaseUrl = providerUrl,
                ComboModel = "combo-model",
                ApiKeyEnv = "TPAI_TEST_NINEROUTER_KEY"
            });

            var readiness = await checker.CheckAsync(CancellationToken.None);

            Assert.True(readiness.Reachable);
            Assert.DoesNotContain(providerUrl, System.Text.Json.JsonSerializer.Serialize(readiness), StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TPAI_TEST_NINEROUTER_KEY", previous);
        }
    }

    // ---------- D2: indexing completion classification ----------

    [Fact]
    public void Indexing_ParserReadyAlone_IsNotSucceeded()
    {
        // indexing-readiness.ready=true is only parser/config preflight.
        var readiness = Json("{\"ready\":true,\"embedding_configured\":true,\"source_count\":1}");
        var (state, _) = IndexingClassifier.Classify(null, readiness, "toan9.pdf");
        Assert.NotEqual(IndexingState.Succeeded, state);
    }

    [Fact]
    public void Indexing_Percent100WithoutFileEvidence_IsNotSucceeded()
    {
        var progress = Json("{\"status\":\"processing\",\"percent\":100}");
        var (state, _) = IndexingClassifier.Classify(progress, null, "toan9.pdf");
        Assert.NotEqual(IndexingState.Succeeded, state);
    }

    [Fact]
    public void Indexing_TerminalSuccessWithFileEvidence_IsSucceeded()
    {
        var progress = Json("{\"status\":\"completed\",\"documents\":[{\"name\":\"toan9.pdf\",\"chunks\":12}]}");
        var (state, evidence) = IndexingClassifier.Classify(progress, null, "toan9.pdf");
        Assert.Equal(IndexingState.Succeeded, state);
        Assert.Contains("toan9.pdf", evidence);
    }

    [Fact]
    public void Indexing_FailedStatus_IsFailed()
    {
        var progress = Json("{\"status\":\"failed\",\"error\":\"embedding provider unavailable\"}");
        var (state, evidence) = IndexingClassifier.Classify(progress, null, "toan9.pdf");
        Assert.Equal(IndexingState.Failed, state);
        Assert.Contains("embedding", evidence, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Indexing_RunningStatus_IsInProgress()
    {
        var progress = Json("{\"status\":\"indexing\",\"stage\":\"embedding\",\"percent\":40}");
        var (state, _) = IndexingClassifier.Classify(progress, null, "toan9.pdf");
        Assert.Equal(IndexingState.InProgress, state);
    }

    [Fact]
    public void Indexing_RealCompletedPayloadWithIndexedCount_IsSucceeded()
    {
        // Shape captured from the live pinned DeepTutor (2026-12-17): stage=completed, indexed_count=1, file_name empty.
        var progress = Json("{\"kb_name\":\"tpai-gate3-probe\",\"task_id\":\"kb_init_example\",\"stage\":\"completed\",\"message\":\"Knowledge base initialization complete!\",\"current\":1,\"total\":1,\"file_name\":\"\",\"progress_percent\":100,\"indexed_count\":1,\"index_changed\":true}");
        var (state, evidence) = IndexingClassifier.Classify(progress, null, "toan9-phuong-trinh-gate3.pdf");
        Assert.Equal(IndexingState.Succeeded, state);
        Assert.Contains("indexed_count=1", evidence);
    }

    [Fact]
    public void Indexing_CompletedWithoutIndexedEvidence_IsNotSucceeded()
    {
        var progress = Json("{\"stage\":\"completed\",\"file_name\":\"\",\"progress_percent\":100}");
        var (state, _) = IndexingClassifier.Classify(progress, null, "toan9.pdf");
        Assert.NotEqual(IndexingState.Succeeded, state);
    }

    // ---------- E: substantive book content extraction ----------

    [Fact]
    public void BookContent_TitlesOnly_IsNotSubstantive()
    {
        var page = Json("{\"id\":\"p1\",\"title\":\"Bai 1\",\"blocks\":[{\"type\":\"heading\",\"text\":\"Bai 1\"}]}");
        var lessons = BookContentExtractor.ExtractLessons(page);
        Assert.False(BookContentExtractor.IsSubstantive(lessons));
    }

    [Fact]
    public void BookContent_RealBodyText_IsSubstantiveAndKeepsCitations()
    {
        var body = string.Join(" ", Enumerable.Repeat("Phuong trinh bac nhat mot an co dang ax+b=0 voi a khac 0; ta chuyen ve thanh -b/a de tim nghiem va kiem tra lai bang cach thay vao phuong trinh goc.", 4));
        var page = Json($$"""
            {"id":"page-1","title":"Bai 1: Giai phuong trinh ax+b=0",
             "blocks":[{"type":"text","content":{{JsonSerializer.Serialize(body)}}},
                       {"type":"text","content":"Vi du: 2x+1=5 => 2x=4 => x=2. Kiem tra: 2*2+1=5 dung."}],
             "citations":["toan9-phuong-trinh-mau.pdf"]}
            """);
        var lessons = BookContentExtractor.ExtractLessons(page);
        Assert.Single(lessons);
        Assert.True(BookContentExtractor.IsSubstantive(lessons));
        Assert.Contains("2x+1=5", lessons[0].BodyText);
        Assert.Contains("toan9-phuong-trinh-mau.pdf", lessons[0].Citations);
    }

    [Fact]
    public void BookContent_SpinePages_AreEnumeratedWithIdsAndTitles()
    {
        var spine = Json("{\"chapters\":[{\"title\":\"Chuong 1\",\"pages\":[{\"id\":\"p1\",\"title\":\"Bai 1\"},{\"id\":\"p2\",\"title\":\"Bai 2\"}]}]}");
        var pages = BookContentExtractor.EnumeratePages(spine);
        Assert.Equal(2, pages.Count);
        Assert.Equal("p1", pages[0].PageId);
        Assert.Equal("Bai 2", pages[1].Title);
    }

    [Fact]
    public void BookContent_RealSectionPayload_IsSubstantiveWithAnchors()
    {
        // Shape captured live: GET page -> {page:{blocks:[{type:section,payload:{intro,subsections:[{heading,body}]},params:{anchors:[{ref,snippet}]}}]}}
        var body = string.Join(" ", Enumerable.Repeat("Phuong trinh tuong duong la hai phuong trinh co cung tap nghiem, vi du 2x+1=5 co nghiem x=2 vi thay x=2 vao hai ve deu bang 5.", 4));
        var pageObj = new
        {
            page = new
            {
                id = "pg_1",
                title = "Bien doi va giai phuong trinh",
                chapter_id = "ch_1",
                blocks = new object[]
                {
                    new
                    {
                        type = "section",
                        payload = new
                        {
                            format = "section",
                            intro = "Gioi thieu nguyen tac bien doi tuong duong giu nguyen tap nghiem qua vi du 2x + 1 = 5.",
                            subsections = new[] { new { heading = "Phuong trinh tuong duong", body } }
                        },
                        @params = new { anchors = new[] { new { kind = "kb", @ref = "tpai-gate3-probe", snippet = "2x + 1 = 5; 2x = 4; x = 2" } } }
                    }
                }
            }
        };
        var page = Json(JsonSerializer.Serialize(pageObj));
        var lessons = BookContentExtractor.ExtractLessons(page);
        Assert.Single(lessons);
        Assert.Equal("pg_1", lessons[0].PageId);
        Assert.True(BookContentExtractor.IsSubstantive(lessons));
        Assert.Contains("bien doi tuong duong", lessons[0].BodyText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(lessons[0].Citations, c => c.Contains("tpai-gate3-probe"));
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("Connection refused (simulated)");
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
