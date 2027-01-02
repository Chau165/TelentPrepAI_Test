using System.Collections.Concurrent;
using System.Text.Json;

namespace TPAI.Module.ExamReadiness.Academic;

public sealed class AcademicProviderDispatchBudgetOptions
{
    public Guid? BatchId { get; init; }
    public int? MaximumDispatches { get; init; }
    public string Operation { get; init; } = "default";
    public int? MaxDeepTutorRequests { get; init; }
    public int? MaxDeepTutorCandidates { get; init; }
}

public interface IAcademicProviderDispatchBudget
{
    Task ReserveAsync(CancellationToken ct);
    Task ReserveDeepTutorAsync(string action, bool isCandidate, CancellationToken ct) => ReserveAsync(ct);
}

/// <summary>
/// Durable, batch-scoped reservation counter for top-level provider-capable
/// application dispatches. A reservation is persisted before the network send,
/// so failures and retries consume the same conservative unit.
/// </summary>
public sealed class AcademicProviderDispatchBudget : IAcademicProviderDispatchBudget
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> ProcessLocks =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly Guid batchId;
    private readonly int maximumDispatches;
    private readonly int? maxDeepTutorRequests;
    private readonly int? maxDeepTutorCandidates;
    private readonly string operation = null!;
    private readonly string statePath = null!;
    private readonly string lockPath = null!;
    private readonly string deepTutorStatePath = null!;
    private readonly string deepTutorLockPath = null!;
    private readonly SemaphoreSlim processLock = null!;
    private readonly SemaphoreSlim deepTutorProcessLock = null!;
    private readonly bool enabled;

    public AcademicProviderDispatchBudget(
        AcademicProviderDispatchBudgetOptions options,
        AcademicStagingOptions staging)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(staging);

        if (options.BatchId is null && options.MaximumDispatches is null)
            return;
        if (options.BatchId is null || options.MaximumDispatches is null || options.BatchId == Guid.Empty ||
            options.MaximumDispatches < 0 || string.IsNullOrWhiteSpace(options.Operation))
            throw new AcademicProviderDispatchBudgetConfigurationException(
                "Academic provider dispatch budget requires a non-empty batch ID, operation and non-negative limit.");

        batchId = options.BatchId.Value;
        maximumDispatches = options.MaximumDispatches.Value;
        maxDeepTutorRequests = options.MaxDeepTutorRequests;
        maxDeepTutorCandidates = options.MaxDeepTutorCandidates;
        if (maxDeepTutorRequests is < 0 || maxDeepTutorCandidates is < 0)
            throw new AcademicProviderDispatchBudgetConfigurationException(
                "Academic DeepTutor budget limits must be non-negative.");
        operation = NormalizeOperation(options.Operation);
        var root = string.IsNullOrWhiteSpace(staging.RootPath)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TalentPrepAI", "staging")
            : staging.RootPath;
        var directory = Path.Combine(root, "dispatch-budgets");
        statePath = Path.Combine(directory, $"academic-provider-budget-{batchId:N}.json");
        lockPath = statePath + ".lock";
        deepTutorStatePath = Path.Combine(directory, $"deeptutor-api-budget-{batchId:N}.json");
        deepTutorLockPath = deepTutorStatePath + ".lock";
        processLock = ProcessLocks.GetOrAdd(Path.GetFullPath(lockPath), _ => new SemaphoreSlim(1, 1));
        deepTutorProcessLock = ProcessLocks.GetOrAdd(Path.GetFullPath(deepTutorLockPath), _ => new SemaphoreSlim(1, 1));
        enabled = true;
    }

    public async Task ReserveDeepTutorAsync(string action, bool isCandidate, CancellationToken ct)
    {
        if (!enabled) return;
        // Backwards compatible: when separate DeepTutor limits are not configured,
        // keep using the single conservative dispatch cap.
        if (maxDeepTutorRequests is null && maxDeepTutorCandidates is null)
        {
            await ReserveAsync(ct);
            return;
        }
        var kind = NormalizeOperation(action);
        ct.ThrowIfCancellationRequested();
        await deepTutorProcessLock.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(deepTutorStatePath)!);
            await using var fileLock = await AcquireFileLockAsync(deepTutorLockPath, ct);
            DeepTutorState? state = null;
            if (File.Exists(deepTutorStatePath))
            {
                try
                {
                    state = JsonSerializer.Deserialize<DeepTutorState>(
                        await File.ReadAllTextAsync(deepTutorStatePath, ct), JsonOptions)
                        ?? throw new JsonException("DeepTutor budget state is empty.");
                }
                catch (JsonException ex)
                {
                    throw new AcademicProviderDispatchBudgetConfigurationException(
                        $"Persisted DeepTutor budget is invalid ({ex.GetType().Name}).");
                }
            }
            if (state is null)
                state = new DeepTutorState(batchId, 0, 0, new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase), DateTimeOffset.UtcNow);
            else if (state.BatchId != batchId || state.TotalRequests < 0 || state.Candidates < 0)
                throw new AcademicProviderDispatchBudgetConfigurationException(
                    "Persisted DeepTutor budget does not match the active batch configuration.");

            if (maxDeepTutorRequests is int reqLimit && state.TotalRequests >= reqLimit)
                throw new AcademicProviderDispatchBudgetExceededException(
                    batchId, $"deeptutor:{kind}", reqLimit, state.TotalRequests);
            if (isCandidate && maxDeepTutorCandidates is int candLimit && state.Candidates >= candLimit)
                throw new AcademicProviderDispatchBudgetExceededException(
                    batchId, "deeptutor:candidate", candLimit, state.Candidates);

            state.ByAction.TryGetValue(kind, out var byKind);
            state.ByAction[kind] = byKind + 1;
            var updated = state with
            {
                TotalRequests = state.TotalRequests + 1,
                Candidates = state.Candidates + (isCandidate ? 1 : 0),
                UpdatedAt = DateTimeOffset.UtcNow
            };
            await WriteJsonAtomicAsync(deepTutorStatePath, updated, ct);
        }
        finally
        {
            deepTutorProcessLock.Release();
        }
    }

    public async Task ReserveAsync(CancellationToken ct)
        => await ReserveAsync(operation, ct);

    public async Task ReserveAsync(string requestedOperation, CancellationToken ct)
    {
        if (!enabled) return;
        var scope = NormalizeOperation(requestedOperation);
        ct.ThrowIfCancellationRequested();

        await processLock.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(statePath)!);
            await using var fileLock = await AcquireFileLockAsync(lockPath, ct);
            var state = await ReadStateAsync(ct);
            if (state is null)
                state = new State(batchId, new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
                    DateTimeOffset.UtcNow);
            else if (state.BatchId != batchId || state.Reservations.Any(entry => entry.Value < 0))
                throw new AcademicProviderDispatchBudgetConfigurationException(
                    "Persisted academic provider dispatch budget does not match the active batch configuration.");

            state.Reservations.TryGetValue(scope, out var reserved);
            if (reserved >= maximumDispatches)
                throw new AcademicProviderDispatchBudgetExceededException(
                    batchId, scope, maximumDispatches, reserved);

            state.Reservations[scope] = reserved + 1;
            await WriteStateAsync(state with { UpdatedAt = DateTimeOffset.UtcNow }, ct);
        }
        finally
        {
            processLock.Release();
        }
    }

    private async Task<State?> ReadStateAsync(CancellationToken ct)
    {
        if (!File.Exists(statePath)) return null;
        try
        {
            var json = await File.ReadAllTextAsync(statePath, ct);
            return JsonSerializer.Deserialize<State>(json, JsonOptions)
                ?? throw new JsonException("Budget state is empty.");
        }
        catch (JsonException ex)
        {
            throw new AcademicProviderDispatchBudgetConfigurationException(
                $"Persisted academic provider dispatch budget is invalid ({ex.GetType().Name}).");
        }
    }

    private async Task WriteStateAsync(State state, CancellationToken ct)
        => await WriteJsonAtomicAsync(statePath, state, ct);

    private static async Task WriteJsonAtomicAsync<T>(string targetPath, T state, CancellationToken ct)
    {
        var tempPath = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, state, JsonOptions, ct);
                await stream.FlushAsync(ct);
                stream.Flush(flushToDisk: true);
            }
            File.Move(tempPath, targetPath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task<FileStream> AcquireFileLockAsync(string path, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                    1, FileOptions.Asynchronous);
            }
            catch (IOException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), ct);
            }
        }
    }

    private static string NormalizeOperation(string value) =>
        string.IsNullOrWhiteSpace(value) ? throw new AcademicProviderDispatchBudgetConfigurationException(
            "Academic provider dispatch budget operation cannot be empty.") : value.Trim().ToLowerInvariant();

    private sealed record State(
        Guid BatchId,
        Dictionary<string, int> Reservations,
        DateTimeOffset UpdatedAt);

    private sealed record DeepTutorState(
        Guid BatchId,
        int TotalRequests,
        int Candidates,
        Dictionary<string, int> ByAction,
        DateTimeOffset UpdatedAt);
}

public sealed class AcademicProviderDispatchBudgetExceededException(
    Guid batchId, string operation, int maximumDispatches, int reservedDispatches)
    : AcademicValidationException("Đã hết ngân sách lượt gọi nhà cung cấp học thuật; không gửi yêu cầu tiếp theo.")
{
    public Guid BatchId { get; } = batchId;
    public string Operation { get; } = operation;
    public int MaximumDispatches { get; } = maximumDispatches;
    public int ReservedDispatches { get; } = reservedDispatches;
}

public sealed class AcademicProviderDispatchBudgetConfigurationException(string message) : InvalidOperationException(message);
