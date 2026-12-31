using System.Collections.Concurrent;
using System.Text.Json;

namespace TPAI.Module.ExamReadiness.Academic;

public sealed class AcademicProviderDispatchBudgetOptions
{
    public Guid? BatchId { get; init; }
    public int? MaximumDispatches { get; init; }
    public string Operation { get; init; } = "default";
}

public interface IAcademicProviderDispatchBudget
{
    Task ReserveAsync(CancellationToken ct);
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
    private readonly string operation = null!;
    private readonly string statePath = null!;
    private readonly string lockPath = null!;
    private readonly SemaphoreSlim processLock = null!;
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
        operation = NormalizeOperation(options.Operation);
        var root = string.IsNullOrWhiteSpace(staging.RootPath)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TalentPrepAI", "staging")
            : staging.RootPath;
        var directory = Path.Combine(root, "dispatch-budgets");
        statePath = Path.Combine(directory, $"academic-provider-budget-{batchId:N}.json");
        lockPath = statePath + ".lock";
        processLock = ProcessLocks.GetOrAdd(Path.GetFullPath(lockPath), _ => new SemaphoreSlim(1, 1));
        enabled = true;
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
    {
        var tempPath = statePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, state, JsonOptions, ct);
                await stream.FlushAsync(ct);
                stream.Flush(flushToDisk: true);
            }
            File.Move(tempPath, statePath, overwrite: true);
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
