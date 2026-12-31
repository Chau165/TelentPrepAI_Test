using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public class AcademicProviderDispatchBudgetTests
{
    [Fact]
    public async Task Zero_limit_rejects_before_first_dispatch()
    {
        var root = NewRoot();
        try
        {
            var budget = CreateBudget(root, Guid.NewGuid(), 0);

            var exhausted = await Assert.ThrowsAsync<AcademicProviderDispatchBudgetExceededException>(
                () => budget.ReserveAsync(CancellationToken.None));

            Assert.Equal(0, exhausted.ReservedDispatches);
            var resumed = CreateBudget(root, exhausted.BatchId, 0);
            await Assert.ThrowsAsync<AcademicProviderDispatchBudgetExceededException>(
                () => resumed.ReserveAsync(CancellationToken.None));
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    [Fact]
    public async Task One_dispatch_limit_survives_budget_service_recreation()
    {
        var root = NewRoot();
        try
        {
            var batchId = Guid.NewGuid();
            await CreateBudget(root, batchId, 1).ReserveAsync(CancellationToken.None);

            var exhausted = await Assert.ThrowsAsync<AcademicProviderDispatchBudgetExceededException>(
                () => CreateBudget(root, batchId, 1).ReserveAsync(CancellationToken.None));

            Assert.Equal(1, exhausted.ReservedDispatches);
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Concurrent_reservations_never_exceed_the_persisted_limit()
    {
        var root = NewRoot();
        try
        {
            var batchId = Guid.NewGuid();
            var attempts = Enumerable.Range(0, 20).Select(async _ =>
            {
                try
                {
                    await CreateBudget(root, batchId, 5).ReserveAsync(CancellationToken.None);
                    return true;
                }
                catch (AcademicProviderDispatchBudgetExceededException)
                {
                    return false;
                }
            });

            Assert.Equal(5, (await Task.WhenAll(attempts)).Count(reserved => reserved));
            var exhausted = await Assert.ThrowsAsync<AcademicProviderDispatchBudgetExceededException>(
                () => CreateBudget(root, batchId, 5).ReserveAsync(CancellationToken.None));
            Assert.Equal(5, exhausted.ReservedDispatches);
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Cancellation_before_reservation_does_not_consume_the_budget()
    {
        var root = NewRoot();
        try
        {
            var budget = CreateBudget(root, Guid.NewGuid(), 1);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => budget.ReserveAsync(cancellation.Token));
            await budget.ReserveAsync(CancellationToken.None);
            await Assert.ThrowsAsync<AcademicProviderDispatchBudgetExceededException>(
                () => budget.ReserveAsync(CancellationToken.None));
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Unconfigured_budget_preserves_existing_unbounded_behavior()
    {
        var root = NewRoot();
        try
        {
            var budget = new AcademicProviderDispatchBudget(
                new AcademicProviderDispatchBudgetOptions(),
                new AcademicStagingOptions { RootPath = root });

            for (var i = 0; i < 3; i++)
                await budget.ReserveAsync(CancellationToken.None);
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Same_batch_keeps_independent_limits_per_operation()
    {
        var root = NewRoot();
        try
        {
            var batchId = Guid.NewGuid();
            await new AcademicProviderDispatchBudget(new AcademicProviderDispatchBudgetOptions
            {
                BatchId = batchId, MaximumDispatches = 1, Operation = "english"
            }, new AcademicStagingOptions { RootPath = root }).ReserveAsync(CancellationToken.None);

            await new AcademicProviderDispatchBudget(new AcademicProviderDispatchBudgetOptions
            {
                BatchId = batchId, MaximumDispatches = 2, Operation = "math"
            }, new AcademicStagingOptions { RootPath = root }).ReserveAsync(CancellationToken.None);
            await new AcademicProviderDispatchBudget(new AcademicProviderDispatchBudgetOptions
            {
                BatchId = batchId, MaximumDispatches = 2, Operation = "math"
            }, new AcademicStagingOptions { RootPath = root }).ReserveAsync(CancellationToken.None);

            var exhausted = await Assert.ThrowsAsync<AcademicProviderDispatchBudgetExceededException>(
                () => new AcademicProviderDispatchBudget(new AcademicProviderDispatchBudgetOptions
                {
                    BatchId = batchId, MaximumDispatches = 1, Operation = "english"
                }, new AcademicStagingOptions { RootPath = root }).ReserveAsync(CancellationToken.None));

            Assert.Equal("english", exhausted.Operation);
            Assert.Equal(1, exhausted.ReservedDispatches);
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Exhausted_budget_blocks_DeepTutor_generation_before_http_send()
    {
        var root = NewRoot();
        try
        {
            var batchId = Guid.NewGuid();
            var budget = CreateBudget(root, batchId, 0);
            var handler = new CountingHandler();
            var client = new DeepTutorClient(
                new HttpClient(handler),
                new DeepTutorOptions
                {
                    BaseUrl = "http://deeptutor.invalid",
                    UsernameEnv = "TPAI_BUDGET_TEST_USER_NOT_SET",
                    PasswordEnv = "TPAI_BUDGET_TEST_PASSWORD_NOT_SET"
                },
                dispatchBudget: budget);

            await Assert.ThrowsAsync<AcademicProviderDispatchBudgetExceededException>(
                () => client.CreateBookAsync([], "offline test", "en", CancellationToken.None));

            Assert.Equal(0, handler.Calls);
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    [Fact]
    public async Task Exhausted_budget_stops_automatic_verification_before_provider_send()
    {
        var root = NewRoot();
        const string keyEnv = "TPAI_BUDGET_TEST_API_KEY_NOT_SET";
        var previousKey = Environment.GetEnvironmentVariable(keyEnv);
        try
        {
            Environment.SetEnvironmentVariable(keyEnv, "offline-test-key");
            var handler = new CountingHandler();
            var validator = new AcademicAutoValidator(handler, new NineRouterOptions
            {
                BaseUrl = "http://ninerouter.invalid/v1",
                ComboModel = "offline-test-model",
                ApiKeyEnv = keyEnv,
                TimeoutSeconds = 10
            }, CreateBudget(root, Guid.NewGuid(), 0));
            var lesson = CreateLesson();

            var validated = await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false);
            var result = Assert.Single(validated);

            Assert.Equal(0, handler.Calls);
            Assert.Contains(result.AutomaticValidationDiagnostics,
                diagnostic => diagnostic.Contains("ngân sách lượt gọi nhà cung cấp học thuật", StringComparison.OrdinalIgnoreCase));
            Assert.Equal("NOT_RUN", Assert.Single(BlueprintBook.ClaimsForReview(result)).MachineResult);
        }
        finally
        {
            Environment.SetEnvironmentVariable(keyEnv, previousKey);
            DeleteRoot(root);
        }
    }

    private static AcademicProviderDispatchBudget CreateBudget(string root, Guid batchId, int maximumDispatches) =>
        new(new AcademicProviderDispatchBudgetOptions
        {
            BatchId = batchId,
            MaximumDispatches = maximumDispatches
        }, new AcademicStagingOptions { RootPath = root });

    private static BlueprintLesson CreateLesson()
    {
        const string sourceText = "The treaty was signed in 1919.";
        const string claimText = "The treaty was signed during 1919.";
        var block = new LessonBlock("budget-claim", "text", "ready", "",
            JsonSerializer.SerializeToElement(new { body = claimText }), [], claimText, null);
        var lesson = new BlueprintLesson(Guid.NewGuid(), "History", "Treaties", "Dates", "Explain the treaty", [],
            "Treaties", "Treaty", block.Text, false, Guid.NewGuid(), "history.pdf", new string('a', 64),
            "book", "page", "history.pdf") { Blocks = [block] };
        var manifest = SourceCoverageManifest.BuildFromPages(
            [sourceText], lesson.Hash, sourceId: lesson.SourceId.ToString("D"), bookId: lesson.Book);
        return lesson with { SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
    }

    private static string NewRoot()
    {
        var root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Temp", "opencode", $"academic-provider-budget-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteRoot(string root)
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }

    private sealed class CountingHandler : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls { get; private set; }
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { })
            });
        }
    }
}
