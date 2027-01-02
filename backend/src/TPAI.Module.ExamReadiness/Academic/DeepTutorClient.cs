using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace TPAI.Module.ExamReadiness.Academic;

/// <summary>Reachable = a response arrived. Healthy = expected successful JSON response (2xx + JSON object). Only Healthy may count toward readiness.</summary>
public sealed record DeepTutorHealth(string Probe, bool Reachable, int? StatusCode, string Detail, bool Healthy = false);

public sealed record DeepTutorReadiness(
    bool DeepTutorReady, IReadOnlyList<DeepTutorHealth> Probes, string Status, string? BlockedReason,
    NineRouterReadiness NineRouter,
    bool ServiceConnected = false, bool AuthValid = false, bool KnowledgeReady = false, bool BooksReady = false,
    bool? EmbeddingReady = null, bool? LlmReady = null, IReadOnlyList<string>? BlockedReasons = null);

public sealed record NineRouterReadiness(bool Configured, bool Reachable, bool ComboAdvertised, string ComboModel, string Detail);

/// <summary>Port: ingest a TalentPrep staged source into a scoped DeepTutor Knowledge Base.</summary>
public interface IAcademicSourceIngestionPort
{
    Task<DeepTutorHealth> GetKnowledgeHealthAsync(CancellationToken ct);
    /// <returns>"CREATED" when the create-with-file call ingested the file, "ALREADY_EXISTS" when the KB name already existed (no upload performed).</returns>
    Task<string> CreateAndUploadAsync(string kbName, string filePath, string originalFileName, CancellationToken ct);
    Task UploadToExistingKbAsync(string kbName, string filePath, string originalFileName, CancellationToken ct);
    Task<JsonElement?> GetIndexingReadinessAsync(string kbName, CancellationToken ct);
    Task<JsonElement?> GetIndexProgressAsync(string kbName, CancellationToken ct);
}

/// <summary>Port: ask DeepTutor for a candidate book proposal/spine (suggestion material only, never official content).</summary>
public interface IAcademicContentGenerationPort
{
    TimeSpan PageTimeout => TimeSpan.FromMinutes(10);
    Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct);
    Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct);
    Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct);
    Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false);
    Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct);
    Task<JsonElement?> RecheckAcademicGateAsync(string bookId, CancellationToken ct) => GetBookAsync(bookId, ct);
    Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct);
    Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct);
    Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct);
    Task<JsonElement> RegenerateBlockAsync(string bookId, string pageId, string blockId, string reason, int revision, CancellationToken ct) =>
        throw new AcademicValidationException("Adapter không hỗ trợ sửa cục bộ.");
}

public sealed record AcademicBlockRecoveryResult(
    Guid OperationId,
    string Status,
    int BookRevision,
    string OriginalBlockHash,
    string CandidateHash,
    JsonElement CandidateBlock);

public sealed record AcademicBlockRecoveryCheckpoint(
    Guid OperationId,
    string BookId,
    string PageId,
    string BlockId,
    int ExpectedRevision,
    string OriginalPayloadHash,
    string Reason,
    string Status,
    string? OriginalBlockHash = null,
    string? CandidateHash = null,
    BlueprintLesson[]? ValidatedLessons = null);

/// <summary>
/// Revision-bound two-step recovery. Proposing never changes the authoritative
/// book; committing replays one durable operation idempotently.
/// </summary>
public interface IAcademicSafeContentRecoveryPort
{
    Task<AcademicBlockRecoveryResult> ProposeBlockRegenerationCandidateAsync(
        string bookId, string pageId, string blockId, string reason, int revision, Guid operationId, CancellationToken ct);
    Task<AcademicBlockRecoveryResult> CommitBlockRegenerationCandidateAsync(
        string bookId, Guid operationId, int expectedRevision, string originalBlockHash, string candidateHash, CancellationToken ct);
}

/// <summary>
/// Real HTTP adapter for the pinned DeepTutor build (commit 1961fbe95a16f03c9e0b79834c4b9344454e42a0, v1.7.7).
/// Routes verified in upstream manifests/routers: /api/auth/login, /api/knowledge-bases/*, /api/books/*.
/// TalentPrep never gives DeepTutor SQL access; the 9Router key never transits this client (DeepTutor holds its own provider config).
/// </summary>
public sealed class DeepTutorClient : IAcademicSourceIngestionPort, IAcademicContentGenerationPort, IAcademicSafeContentRecoveryPort
{
    private readonly HttpClient http;
    private readonly DeepTutorOptions options;
    private readonly ILogger<DeepTutorClient>? logger;
    private readonly IAcademicProviderDispatchBudget? dispatchBudget;
    public TimeSpan PageTimeout => TimeSpan.FromSeconds(Math.Clamp(options.GenerationTimeoutSeconds, 1, 3600));

    public DeepTutorClient(
        HttpClient http,
        DeepTutorOptions options,
        ILogger<DeepTutorClient>? logger = null,
        IAcademicProviderDispatchBudget? dispatchBudget = null)
    {
        this.http = http;
        this.options = options;
        this.logger = logger;
        this.dispatchBudget = dispatchBudget;
        // Per-operation timeouts are enforced via CancellationTokenSource (SendOnceAsync);
        // disable HttpClient's default 100s timeout so long generations (minutes per page) are not cut.
        this.http.Timeout = Timeout.InfiniteTimeSpan;
    }
    // One shared DeepTutor *service-account* session for this process (not a per-end-user session),
    // guarded by a semaphore; refreshed on expiry/401. Cookie value never leaves the server process.
    private static readonly SemaphoreSlim SessionGate = new(1, 1);
    private static string? SharedCookie;
    private static DateTimeOffset SharedCookieExpires = DateTimeOffset.MinValue;

    private string Base
    {
        get
        {
            var baseUrl = options.BaseUrl?.Trim();
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new DeepTutorConfigurationException("Chưa cấu hình địa chỉ DeepTutor hợp lệ. DeepTutor:BaseUrl cần là URL tuyệt đối bắt đầu bằng http:// hoặc https://.");
            return baseUrl!.TrimEnd('/');
        }
    }
    private bool HasCredentials() =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(options.UsernameEnv)) &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(options.PasswordEnv));

    public async Task<DeepTutorHealth> GetKnowledgeHealthAsync(CancellationToken ct) => await ProbeAsync("/api/knowledge-bases/health", ct);
    public async Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct) => await ProbeAsync("/api/books/health", ct);

    private async Task<DeepTutorHealth> ProbeAsync(string path, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Min(options.TimeoutSeconds, 30)));
            using var response = await http.GetAsync(Base + path, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            // Healthy requires an expected successful JSON object — 401/403/404/5xx/timeouts/HTML are never healthy.
            var healthy = response.IsSuccessStatusCode && IsJsonObject(body);
            var detail = healthy ? "OK" : $"HTTP {(int)response.StatusCode}" + (response.IsSuccessStatusCode ? " (non-JSON-object body)" : "");
            return new DeepTutorHealth(path, true, (int)response.StatusCode, detail, healthy);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return new DeepTutorHealth(path, false, null, Redact(ex.Message), false);
        }
    }

    private static bool IsJsonObject(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException) { return false; }
    }

    public async Task<string> CreateAndUploadAsync(string kbName, string filePath, string originalFileName, CancellationToken ct)
    {
        // Pinned contract: POST /api/knowledge-bases (multipart name+files) creates the KB and ingests the file once.
        // A name conflict means "already exists" — report it distinctly; the caller decides whether an upload is still needed.
        // Unrelated 4xx/5xx are errors, never silently retried as a second upload.
        using var createResponse = await SendAsync(() => BuildMultipart(kbName, filePath, originalFileName), HttpMethod.Post, "/api/knowledge-bases", ct);
        if (createResponse.IsSuccessStatusCode) return "CREATED";
        var createBody = await createResponse.Content.ReadAsStringAsync(ct);
        if ((int)createResponse.StatusCode == 409 || createBody.Contains("already exists", StringComparison.OrdinalIgnoreCase) || createBody.Contains("already_exists", StringComparison.OrdinalIgnoreCase))
            return "ALREADY_EXISTS";
        var (code, detail) = ExtractSafeDiagnostic(createBody);
        const string operation = "POST /api/knowledge-bases";
        logger?.LogWarning("DeepTutor upstream failure: operation={Operation} status={Status} code={Code} detail={Detail}",
            operation, (int)createResponse.StatusCode, code, detail);
        throw new DeepTutorUpstreamException($"DeepTutor create KB failed (HTTP {(int)createResponse.StatusCode}): {Redact(Truncate(createBody, 300))}")
        {
            StatusCode = createResponse.StatusCode,
            Operation = operation,
            UpstreamCode = code,
            SafeDiagnostic = detail
        };
    }

    public async Task UploadToExistingKbAsync(string kbName, string filePath, string originalFileName, CancellationToken ct)
    {
        var path = $"/api/knowledge-bases/{Uri.EscapeDataString(kbName)}/upload";
        using var uploadResponse = await SendAsync(() => BuildMultipart(kbName, filePath, originalFileName, includeName: false), HttpMethod.Post, path, ct);
        if (!uploadResponse.IsSuccessStatusCode)
        {
            var body = await uploadResponse.Content.ReadAsStringAsync(ct);
            var (code, detail) = ExtractSafeDiagnostic(body);
            var operation = $"POST {path}";
            logger?.LogWarning("DeepTutor upstream failure: operation={Operation} status={Status} code={Code} detail={Detail}",
                operation, (int)uploadResponse.StatusCode, code, detail);
            throw new DeepTutorUpstreamException($"DeepTutor upload failed (HTTP {(int)uploadResponse.StatusCode}): {Redact(Truncate(body, 300))}")
            {
                StatusCode = uploadResponse.StatusCode,
                Operation = operation,
                UpstreamCode = code,
                SafeDiagnostic = detail
            };
        }
    }

    private static MultipartFormDataContent BuildMultipart(string kbName, string filePath, string originalFileName, bool includeName = true)
    {
        var content = new MultipartFormDataContent();
        if (includeName) content.Add(new StringContent(kbName), "name");
        var fileContent = new StreamContent(File.OpenRead(filePath));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(GuessMediaType(originalFileName));
        content.Add(fileContent, "files", originalFileName);
        return content;
    }

    public async Task<JsonElement?> GetIndexingReadinessAsync(string kbName, CancellationToken ct)
    {
        using var response = await SendAsync(() => null, HttpMethod.Get, $"/api/knowledge-bases/{Uri.EscapeDataString(kbName)}/indexing-readiness", ct);
        if (!response.IsSuccessStatusCode) return null;
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement.Clone();
    }

    public async Task<JsonElement?> GetIndexProgressAsync(string kbName, CancellationToken ct)
    {
        using var response = await SendAsync(() => null, HttpMethod.Get, $"/api/knowledge-bases/{Uri.EscapeDataString(kbName)}/progress", ct);
        if (!response.IsSuccessStatusCode) return null;
        var body = await response.Content.ReadAsStringAsync(ct);
        try { return JsonDocument.Parse(body).RootElement.Clone(); }
        catch (JsonException) { return null; }
    }

    public async Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct)
    {
        var payload = new
        {
            source_refs = Array.Empty<object>(),
            user_intent = userIntent,
            knowledge_bases = knowledgeBases,
            language = language,
            fallback_language = language,
            depth = "standard"
        };
        using var response = await SendAsync(() => JsonContent.Create(payload), HttpMethod.Post, "/api/books", ct, generation: true);
        return await ReadJsonOrThrowAsync(response, "POST /api/books", ct);
    }

    public async Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct)
    {
        var payload = JsonSerializer.SerializeToElement(new { book_id = bookId, proposal });
        using var response = await SendAsync(() => JsonContent.Create(payload), HttpMethod.Post, "/api/books/confirm-proposal", ct, generation: true);
        return await ReadJsonOrThrowAsync(response, "POST /api/books/confirm-proposal", ct);
    }

    public async Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false)
    {
        var payload = JsonSerializer.SerializeToElement(new { book_id = bookId, spine, auto_compile = autoCompile });
        using var response = await SendAsync(() => JsonContent.Create(payload), HttpMethod.Post, "/api/books/confirm-spine", ct, generation: autoCompile);
        return await ReadJsonOrThrowAsync(response, "POST /api/books/confirm-spine", ct);
    }

    public async Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct)
    {
        var path = $"/api/books/{Uri.EscapeDataString(bookId)}";
        using var response = await SendAsync(() => null, HttpMethod.Get, path, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await ReadJsonOrThrowAsync(response, $"GET {path}", ct);
    }

    public async Task<JsonElement?> RecheckAcademicGateAsync(string bookId, CancellationToken ct)
    {
        var path = $"/api/books/{Uri.EscapeDataString(bookId)}/academic-recheck";
        using var response = await SendAsync(() => JsonContent.Create(new { }), HttpMethod.Post, path, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await ReadJsonOrThrowAsync(response, $"POST {path}", ct);
    }

    public async Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct)
    {
        var path = $"/api/books/{Uri.EscapeDataString(bookId)}/spine";
        using var response = await SendAsync(() => null, HttpMethod.Get, path, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await ReadJsonOrThrowAsync(response, $"GET {path}", ct);
    }

    public async Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct)
    {
        var payload = JsonSerializer.SerializeToElement(new { book_id = bookId, page_id = pageId });
        using var response = await SendAsync(() => JsonContent.Create(payload), HttpMethod.Post, "/api/books/compile-page", ct, generation: true);
        return await ReadJsonOrThrowAsync(response, "POST /api/books/compile-page", ct);
    }

    public async Task<JsonElement> RegenerateBlockAsync(string bookId, string pageId, string blockId, string reason, int revision, CancellationToken ct)
    {
        var payload = new { book_id = bookId, page_id = pageId, block_id = blockId, expected_revision = revision,
            params_override = new { _recovery_hint = "Automatic academic verification found: " + reason } };
        using var response = await SendAsync(() => JsonContent.Create(payload), HttpMethod.Post, "/api/books/regenerate-block", ct, generation: true);
        return await ReadJsonOrThrowAsync(response, "POST /api/books/regenerate-block", ct);
    }

    public async Task<AcademicBlockRecoveryResult> ProposeBlockRegenerationCandidateAsync(
        string bookId, string pageId, string blockId, string reason, int revision, Guid operationId, CancellationToken ct)
    {
        var allowBridgeEdit = reason.Contains("bridge_text", StringComparison.OrdinalIgnoreCase) ||
                              reason.Contains("bridge text", StringComparison.OrdinalIgnoreCase);
        object paramsOverride = allowBridgeEdit
            ? new { _recovery_hint = "Automatic academic verification found: " + reason, _allow_bridge_edit = true }
            : new { _recovery_hint = "Automatic academic verification found: " + reason };
        var payload = new
        {
            book_id = bookId,
            page_id = pageId,
            block_id = blockId,
            expected_revision = revision,
            operation_id = operationId,
            params_override = paramsOverride
        };
        using var response = await SendAsync(
            () => JsonContent.Create(payload),
            HttpMethod.Post,
            "/api/books/regenerate-block/propose",
            ct,
            generation: true,
            deepTutorBudgetAction: "propose",
            isCandidate: true);
        return ParseAcademicBlockRecovery(
            await ReadJsonOrThrowAsync(response, "POST /api/books/regenerate-block/propose", ct));
    }

    public async Task<AcademicBlockRecoveryResult> CommitBlockRegenerationCandidateAsync(
        string bookId, Guid operationId, int expectedRevision, string originalBlockHash, string candidateHash,
        CancellationToken ct)
    {
        var payload = new
        {
            book_id = bookId,
            operation_id = operationId,
            expected_revision = expectedRevision,
            original_block_hash = originalBlockHash,
            candidate_hash = candidateHash
        };
        using var response = await SendAsync(
            () => JsonContent.Create(payload),
            HttpMethod.Post,
            "/api/books/regenerate-block/commit",
            ct,
            generation: false,
            deepTutorBudgetAction: "commit",
            isCandidate: false);
        return ParseAcademicBlockRecovery(
            await ReadJsonOrThrowAsync(response, "POST /api/books/regenerate-block/commit", ct));
    }

    private static AcademicBlockRecoveryResult ParseAcademicBlockRecovery(JsonElement root)
    {
        if (!root.TryGetProperty("operation_id", out var operationId) ||
            !operationId.TryGetGuid(out var parsedOperationId) ||
            !root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String ||
            status.GetString() is not { Length: > 0 } state ||
            !root.TryGetProperty("book_revision", out var revision) || !revision.TryGetInt32(out var bookRevision) ||
            !root.TryGetProperty("original_block_hash", out var originalHash) || originalHash.ValueKind != JsonValueKind.String ||
            originalHash.GetString() is not { Length: 64 } original ||
            !root.TryGetProperty("candidate_hash", out var candidateHash) || candidateHash.ValueKind != JsonValueKind.String ||
            candidateHash.GetString() is not { Length: 64 } candidate ||
            !root.TryGetProperty("candidate", out var block) || block.ValueKind != JsonValueKind.Object)
            throw new JsonException("DeepTutor academic recovery response invalid");
        return new AcademicBlockRecoveryResult(parsedOperationId, state, bookRevision, original, candidate, block.Clone());
    }

    public async Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct)
    {
        var path = $"/api/books/{Uri.EscapeDataString(bookId)}/pages/{Uri.EscapeDataString(pageId)}";
        using var response = await SendAsync(() => null, HttpMethod.Get, path, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        return await ReadJsonOrThrowAsync(response, $"GET {path}", ct);
    }

    /// <summary>Send with the shared service session; on 401 the session is refreshed once and the request resent (request was rejected before processing).</summary>
    private async Task<HttpResponseMessage> SendAsync(Func<HttpContent?> makeContent, HttpMethod method, string path,
        CancellationToken ct, bool generation = false, string? deepTutorBudgetAction = null, bool isCandidate = false)
    {
        _ = Base; // Validate configuration before auth or multipart content is created.
        await EnsureSessionAsync(ct);
        if (deepTutorBudgetAction is not null && dispatchBudget is not null)
            await dispatchBudget.ReserveDeepTutorAsync(deepTutorBudgetAction, isCandidate, ct);
        else if (generation && dispatchBudget is not null)
            await dispatchBudget.ReserveAsync(ct);
        var response = await SendOnceAsync(makeContent, method, path, ct, generation);
        if ((int)response.StatusCode == 401 && HasCredentials())
        {
            response.Dispose();
            await EnsureSessionAsync(ct, force: true);
            if (deepTutorBudgetAction is not null && dispatchBudget is not null)
                await dispatchBudget.ReserveDeepTutorAsync(deepTutorBudgetAction, isCandidate, ct);
            else if (generation && dispatchBudget is not null)
                await dispatchBudget.ReserveAsync(ct);
            response = await SendOnceAsync(makeContent, method, path, ct, generation);
        }
        return response;
    }

    private async Task<HttpResponseMessage> SendOnceAsync(Func<HttpContent?> makeContent, HttpMethod method, string path, CancellationToken ct, bool generation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(generation ? options.GenerationTimeoutSeconds : options.TimeoutSeconds));
        using var request = new HttpRequestMessage(method, Base + path) { Content = makeContent() };
        var cookie = SharedCookie;
        if (!string.IsNullOrEmpty(cookie)) request.Headers.TryAddWithoutValidation("Cookie", cookie);
        return await http.SendAsync(request, timeout.Token);
    }

    private async Task EnsureSessionAsync(CancellationToken ct, bool force = false)
    {
        var username = Environment.GetEnvironmentVariable(options.UsernameEnv);
        var password = Environment.GetEnvironmentVariable(options.PasswordEnv);
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password)) return; // DeepTutor may have auth disabled locally.
        if (!force && !string.IsNullOrEmpty(SharedCookie) && SharedCookieExpires > DateTimeOffset.UtcNow) return;
        await SessionGate.WaitAsync(ct);
        try
        {
            if (!force && !string.IsNullOrEmpty(SharedCookie) && SharedCookieExpires > DateTimeOffset.UtcNow) return;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var response = await http.PostAsJsonAsync(Base + "/api/auth/login", new { username, password }, timeout.Token);
            if (response.IsSuccessStatusCode && response.Headers.TryGetValues("Set-Cookie", out var cookies))
            {
                var cookieValues = cookies.ToArray();
                SharedCookie = string.Join("; ", cookieValues.Select(c => c.Split(';')[0]));
                SharedCookieExpires = DateTimeOffset.UtcNow.AddMinutes(45);
                foreach (var raw in cookieValues)
                {
                    var maxAgePart = raw.Split(';').Select(s => s.Trim()).FirstOrDefault(s => s.StartsWith("Max-Age=", StringComparison.OrdinalIgnoreCase));
                    if (maxAgePart is not null && int.TryParse(maxAgePart["Max-Age=".Length..], out var seconds) && seconds > 0)
                        SharedCookieExpires = DateTimeOffset.UtcNow.AddSeconds(Math.Max(30, seconds - 30));
                }
            }
            else if (force)
            {
                SharedCookie = null;
                SharedCookieExpires = DateTimeOffset.MinValue;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // Health probes will surface unreachability; session failure is never dressed up as success.
        }
        finally
        {
            SessionGate.Release();
        }
    }

    private async Task<JsonElement> ReadJsonOrThrowAsync(HttpResponseMessage response, string operation, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            var (code, detail) = ExtractSafeDiagnostic(body);
            logger?.LogWarning("DeepTutor upstream failure: operation={Operation} status={Status} code={Code} detail={Detail}",
                operation, (int)response.StatusCode, code, detail);
            throw new DeepTutorUpstreamException($"DeepTutor HTTP {(int)response.StatusCode} ({operation})")
            {
                StatusCode = response.StatusCode,
                Operation = operation,
                UpstreamCode = code,
                SafeDiagnostic = detail
            };
        }
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static (string? Code, string? Detail) ExtractSafeDiagnostic(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return (null, null);
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return (null, null);
            string? code = TryReadSafeField(root, "code");
            string? detail = TryReadSafeField(root, "detail")
                ?? TryReadSafeField(root, "error")
                ?? TryReadSafeField(root, "message");
            if (detail is null && root.TryGetProperty("detail", out var detailObj) && detailObj.ValueKind == JsonValueKind.Object)
            {
                code ??= TryReadSafeField(detailObj, "code");
                detail = TryReadSafeField(detailObj, "message") ?? TryReadSafeField(detailObj, "error");
            }
            if (detail is null && root.TryGetProperty("detail", out var detailArr) && detailArr.ValueKind == JsonValueKind.Array)
            {
                var items = new List<string>(3);
                foreach (var item in detailArr.EnumerateArray())
                {
                    if (items.Count >= 3 || item.ValueKind != JsonValueKind.Object) continue;
                    var msg = TryReadSafeField(item, "msg");
                    if (msg is null) continue;
                    var loc = item.TryGetProperty("loc", out var locEl) && locEl.ValueKind == JsonValueKind.Array
                        ? string.Join(".", locEl.EnumerateArray()
                            .Select(p => p.ValueKind == JsonValueKind.String ? p.GetString() : p.ValueKind == JsonValueKind.Number ? p.GetRawText() : null)
                            .Where(s => !string.IsNullOrWhiteSpace(s)))
                        : null;
                    items.Add(string.IsNullOrWhiteSpace(loc) ? msg : $"{loc}: {msg}");
                }
                if (items.Count > 0) detail = Redact(Truncate(string.Join("; ", items), 300));
            }
            return (code, detail);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static string? TryReadSafeField(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var val) || val.ValueKind != JsonValueKind.String) return null;
        var text = val.GetString()?.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return string.IsNullOrEmpty(text) ? null : Redact(Truncate(text, 300));
    }

    private static string GuessMediaType(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".md" => "text/markdown",
        _ => "text/plain"
    };

    internal static string Truncate(string value, int max) => value.Length <= max ? value : value[..max] + "...";
    internal static string Redact(string value)
    {
        // Defensive redaction: never let a credential-shaped token reach logs or API responses.
        var result = value;
        foreach (var varName in new[] { "NINEROUTER_API_KEY", "DEEPTUTOR_SERVICE_PASSWORD", "ACADEMIC_BOOTSTRAP_PASSWORD" })
        {
            var v = Environment.GetEnvironmentVariable(varName);
            if (!string.IsNullOrEmpty(v)) result = result.Replace(v, "[REDACTED]", StringComparison.Ordinal);
        }
        return result;
    }
}

public sealed class DeepTutorUpstreamException(string message) : Exception(message)
{
    public HttpStatusCode? StatusCode { get; init; }
    public string? Operation { get; init; }
    public string? UpstreamCode { get; init; }
    public string? SafeDiagnostic { get; init; }
}

public sealed class DeepTutorConfigurationException(string message) : HttpRequestException(message);

/// <summary>Server-side-only check of the local 9Router gateway. The API key is read from a local env var and never exposed to the browser.</summary>
public sealed class NineRouterReadinessChecker(IHttpClientFactory httpFactory, NineRouterOptions options)
{
    public async Task<NineRouterReadiness> CheckAsync(CancellationToken ct)
    {
        var key = Environment.GetEnvironmentVariable(options.ApiKeyEnv);
        if (string.IsNullOrWhiteSpace(key))
            return new NineRouterReadiness(false, false, false, options.ComboModel, "Chưa cấu hình khóa 9Router cục bộ (biến môi trường bị thiếu).");
        try
        {
            var http = httpFactory.CreateClient("ninerouter");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
            using var request = new HttpRequestMessage(HttpMethod.Get, options.BaseUrl.TrimEnd('/') + "/models");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await http.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
                return new NineRouterReadiness(true, false, false, options.ComboModel, $"9Router trả HTTP {(int)response.StatusCode} cho /models.");
            var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token)).RootElement;
            var advertised = root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array &&
                data.EnumerateArray().Any(m => m.TryGetProperty("id", out var id) && id.GetString() == options.ComboModel);
            var member = root.TryGetProperty("data", out var d2) && d2.ValueKind == JsonValueKind.Array &&
                d2.EnumerateArray().Any(m => m.TryGetProperty("id", out var id) && id.GetString() == "cx/gpt-6-luna");
            return new NineRouterReadiness(true, true, advertised, options.ComboModel,
                advertised ? $"Combo '{options.ComboModel}' được /v1/models quảng cáo; route thành viên cx/gpt-6-luna {(member ? "tồn tại" : "không thấy trong danh mục")}.".Trim() : $"9Router reachable nhưng không quảng cáo combo '{options.ComboModel}'.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new NineRouterReadiness(true, false, false, options.ComboModel, $"Không gọi được 9Router: {DeepTutorClient.Redact(ex.Message)}");
        }
    }
}
