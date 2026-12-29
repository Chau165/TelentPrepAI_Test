using System.Security.Cryptography;
using System.Text.Json;

namespace TPAI.Module.ExamReadiness.Academic;

/// <summary>
/// Private, durable staging for uploaded sources BEFORE a Skill/CurriculumUnit exists.
/// The 60-table schema forbids learning_materials rows without curriculum_unit_id or skill_id
/// (CK_material_scope), so staging lives only in this filesystem manifest — never a business table.
/// </summary>
public sealed class StagedSourceManifest
{
    public Guid Id { get; set; }
    public Guid? FlowId { get; set; }
    public string OriginalFileName { get; set; } = "";
    public string StoredFileName { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string ContentType { get; set; } = "";
    public string? Title { get; set; }
    public string? SourceCitation { get; set; }
    public Guid UploadedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string Status { get; set; } = "STAGED"; // STAGED|LINKED|INDEXING|INDEXED|INDEX_FAILED|BLOCKED|FAILED
    public Guid? LearningMaterialId { get; set; }
    public Guid? SkillId { get; set; }
    public Guid? CurriculumUnitId { get; set; }
    public string? KnowledgeBaseName { get; set; }
    public string? LastError { get; set; }
    // Gate 3 indexing durability (manifest-only, backward compatible with older manifest files):
    public bool UpstreamUploadConfirmed { get; set; }
    public int UploadAttempts { get; set; }
    public string? IndexTaskId { get; set; }
    public DateTimeOffset? IndexStartedAt { get; set; }
    public DateTimeOffset? IndexUpdatedAt { get; set; }
    public string? IndexEvidence { get; set; }
}

public sealed class SourceStagingService(AcademicStagingOptions options)
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".pdf", ".docx", ".txt", ".md", ".png", ".jpg", ".jpeg" };

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public int MaxRepairAttempts => Math.Clamp(options.MaxRepairAttempts, 1, 3);
    public int MinimumEvidenceLength => Math.Clamp(options.MinimumEvidenceLength, 16, 200);
    public bool StrictContractDiagnostics => options.StrictContractDiagnostics;
    public bool SourceCoverageManifest => options.SourceCoverageManifest;
    public bool RelationSemantics => options.RelationSemantics;
    public bool DeterministicDeduplication => options.DeterministicDeduplication;
    public bool ProvenanceV2 => options.ProvenanceV2;

    public string RootPath => string.IsNullOrWhiteSpace(options.RootPath)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TalentPrepAI", "staging")
        : options.RootPath;

    private string SourcesDir => Path.Combine(RootPath, "sources");
    private string JobsDir => Path.Combine(RootPath, "generation-jobs");

    public async Task<StagedSourceManifest> StageAsync(Stream content, string originalFileName, string contentType, string? title, string? sourceCitation, Guid uploadedBy, CancellationToken ct)
    {
        var extension = Path.GetExtension(originalFileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(extension))
            throw new AcademicValidationException($"Định dạng không được hỗ trợ: '{extension}'. Chỉ chấp nhận PDF, DOCX, TXT, MD, PNG, JPG.");
        var safeName = Path.GetFileName(originalFileName);
        if (string.IsNullOrWhiteSpace(safeName) || safeName.Contains("..")) throw new AcademicValidationException("Tên tệp không hợp lệ.");

        var id = Guid.NewGuid();
        var storedName = $"{id:N}{extension}";
        var dir = Path.Combine(SourcesDir, id.ToString("N"));
        Directory.CreateDirectory(dir);
        var fullPath = Path.Combine(dir, storedName);
        EnsureUnderRoot(fullPath);

        long total = 0;
        byte[] header = new byte[8192];
        int headerLen = 0;
        string sha256;
        await using (var output = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        using (var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await content.ReadAsync(buffer, ct)) > 0)
            {
                total += read;
                if (total > options.MaxFileBytes)
                {
                    output.Dispose();
                    TryDelete(fullPath);
                    throw new AcademicValidationException($"Tệp vượt quá giới hạn {options.MaxFileBytes / (1024 * 1024)} MB.");
                }
                if (headerLen < header.Length)
                {
                    var take = Math.Min(header.Length - headerLen, read);
                    Array.Copy(buffer, 0, header, headerLen, take);
                    headerLen += take;
                }
                hasher.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
            }
            sha256 = Convert.ToHexString(hasher.GetCurrentHash()).ToLowerInvariant();
        }
        if (total == 0) { TryDelete(fullPath); throw new AcademicValidationException("Tệp rỗng."); }
        ValidateSignature(extension, header.AsSpan(0, headerLen));

        var manifest = new StagedSourceManifest
        {
            Id = id, OriginalFileName = safeName, StoredFileName = storedName, Sha256 = sha256,
            SizeBytes = total, ContentType = contentType, Title = title, SourceCitation = sourceCitation,
            UploadedBy = uploadedBy, CreatedAt = DateTimeOffset.UtcNow, Status = "STAGED"
        };
        await WriteManifestAsync(Path.Combine(SourcesDir, id.ToString("N"), "manifest.json"), manifest, ct);
        return manifest;
    }

    public async Task<StagedSourceManifest?> GetAsync(Guid id, CancellationToken ct)
    {
        var path = Path.Combine(SourcesDir, id.ToString("N"), "manifest.json");
        if (!File.Exists(path)) return null;
        var json = await File.ReadAllTextAsync(path, ct);
        return JsonSerializer.Deserialize<StagedSourceManifest>(json, JsonOptions);
    }

    public async Task SaveAsync(StagedSourceManifest manifest, CancellationToken ct) =>
        await WriteManifestAsync(Path.Combine(SourcesDir, manifest.Id.ToString("N"), "manifest.json"), manifest, ct);

    public Task<bool> DeleteAsync(Guid id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dir = Path.Combine(SourcesDir, id.ToString("N"));
        EnsureUnderRoot(dir);
        if (!Directory.Exists(dir)) return Task.FromResult(false);
        Directory.Delete(dir, recursive: true);
        return Task.FromResult(true);
    }

    /// <summary>All staged-source manifests (for KB authorization scoping). Corrupt entries are skipped.</summary>
    public async Task<IReadOnlyList<StagedSourceManifest>> ListManifestsAsync(CancellationToken ct)
    {
        var result = new List<StagedSourceManifest>();
        if (!Directory.Exists(SourcesDir)) return result;
        foreach (var path in Directory.EnumerateFiles(SourcesDir, "manifest.json", SearchOption.AllDirectories))
        {
            try
            {
                var manifest = JsonSerializer.Deserialize<StagedSourceManifest>(await File.ReadAllTextAsync(path, ct), JsonOptions);
                if (manifest is not null) result.Add(manifest);
            }
            catch (JsonException) { /* skip corrupt manifest */ }
        }
        return result;
    }

    public string GetStoredFilePath(StagedSourceManifest manifest)
    {
        var full = Path.Combine(SourcesDir, manifest.Id.ToString("N"), manifest.StoredFileName);
        EnsureUnderRoot(full);
        return full;
    }

    // ---- generation-job manifests (external job state, NOT authoritative SQL business data) ----

    // Serialize lookup + atomic manifest creation in this API process.
    private static readonly SemaphoreSlim JobCreation = new(1, 1);

    public async Task<GenerationJobManifest> CreateJobAsync(Guid curriculumVersionId, Guid createdBy, string? idempotencyKey,
        CancellationToken ct, bool blueprint = false)
    {
        await JobCreation.WaitAsync(ct);
        try { return await FindOrCreateAsync(curriculumVersionId, createdBy, idempotencyKey, blueprint, ct); }
        finally { JobCreation.Release(); }
    }

    private async Task<GenerationJobManifest> FindOrCreateAsync(Guid curriculumVersionId, Guid createdBy,
        string? idempotencyKey, bool blueprint, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            Directory.CreateDirectory(JobsDir);
            foreach (var file in Directory.EnumerateFiles(JobsDir, "*.json"))
            {
                var existing = await TryReadJobAsync(file, ct);
                if (existing is not null && existing.CreatedBy == createdBy &&
                    (existing.Blueprint == null || existing.Blueprint == blueprint) &&
                    existing.IdempotencyKey == idempotencyKey && existing.CurriculumVersionId == curriculumVersionId)
                    return existing; // idempotent replay: no duplicate generation
            }
        }
        var job = new GenerationJobManifest
        {
            Id = Guid.NewGuid(), CurriculumVersionId = curriculumVersionId, CreatedBy = createdBy, Blueprint = blueprint,
            IdempotencyKey = idempotencyKey, Status = "QUEUED", AcademicValidationStatus = "NOT_RUN",
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        };
        await SaveJobAsync(job, ct);
        return job;
    }

    public async Task<GenerationJobManifest?> GetJobAsync(Guid id, CancellationToken ct) =>
        await TryReadJobAsync(Path.Combine(JobsDir, $"{id:N}.json"), ct);

    /// <summary>All persisted generation-job manifests (newest update first). Corrupt entries are skipped.</summary>
    public async Task<IReadOnlyList<GenerationJobManifest>> ListJobsAsync(CancellationToken ct, bool requireComplete = false)
    {
        var result = new List<GenerationJobManifest>();
        if (!Directory.Exists(JobsDir)) return result;
        foreach (var file in Directory.EnumerateFiles(JobsDir, "*.json"))
        {
            var job = await TryReadJobAsync(file, ct);
            if (job is not null) result.Add(job);
            else if (requireComplete && File.Exists(file))
                throw new AcademicValidationException("Không đọc được trạng thái tác vụ kiểm định. Cần hệ thống kiểm tra trước khi phê duyệt.");
        }
        return result.OrderByDescending(j => j.UpdatedAt).ToList();
    }

    public async Task SaveJobAsync(GenerationJobManifest job, CancellationToken ct)
    {
        Directory.CreateDirectory(JobsDir);
        job.UpdatedAt = DateTimeOffset.UtcNow;
        await WriteManifestAsync(Path.Combine(JobsDir, $"{job.Id:N}.json"), job, ct);
    }

    public async Task SaveBlueprintPageCheckpointAsync(GenerationJobManifest job, BlueprintPageCheckpoint checkpoint,
        CancellationToken ct, bool allowRevisionAdvance = false)
    {
        if (job.Blueprint != true || job.Id == Guid.Empty || job.CreatedBy == Guid.Empty ||
            checkpoint.FlowId != job.CurriculumVersionId || checkpoint.CreatedBy != job.CreatedBy ||
            checkpoint.BlueprintRevision != job.BlueprintRevision || checkpoint.SourceId != job.SourceId ||
            checkpoint.SourceHash != job.SourceHash || checkpoint.BookId != job.ExternalBookId ||
            checkpoint.SpineResponseSha256 != checkpoint.Lesson.DeepTutorProvenance?.SpineResponseSha256 ||
            checkpoint.PageId != checkpoint.Lesson.Page || checkpoint.BookId != checkpoint.Lesson.Book ||
            checkpoint.SourceId != checkpoint.Lesson.SourceId || checkpoint.SourceHash != checkpoint.Lesson.Hash ||
            checkpoint.Lesson.GenerationJobId != job.Id)
            throw new AcademicValidationException("Checkpoint bài học không khớp tác vụ, nguồn hoặc phiên bản.");

        job.BlueprintPageCheckpoints ??= [];
        var existingIndex = job.BlueprintPageCheckpoints.FindIndex(item => item.PageId == checkpoint.PageId);
        if (existingIndex >= 0)
        {
            var existing = job.BlueprintPageCheckpoints[existingIndex];
            if (existing.FlowId != checkpoint.FlowId || existing.CreatedBy != checkpoint.CreatedBy ||
                (existing.BlueprintRevision != checkpoint.BlueprintRevision && !allowRevisionAdvance) || existing.SourceId != checkpoint.SourceId ||
                existing.SourceHash != checkpoint.SourceHash || existing.BookId != checkpoint.BookId)
                throw new AcademicValidationException("Checkpoint cũ thuộc nguồn hoặc phiên bản khác. Hãy tạo phiên bản mới.");
            job.BlueprintPageCheckpoints[existingIndex] = checkpoint;
        }
        else
        {
            job.BlueprintPageCheckpoints.Add(checkpoint);
        }

        job.CreatedDraftUnits = job.BlueprintPageCheckpoints.Count;
        await SaveJobAsync(job, ct);
    }

    private async Task<GenerationJobManifest?> TryReadJobAsync(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<GenerationJobManifest>(await File.ReadAllTextAsync(path, ct), JsonOptions); }
        catch (JsonException) { return null; }
    }

    private static async Task WriteManifestAsync(string path, object manifest, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(manifest, JsonOptions), ct);
        File.Move(temp, path, overwrite: true); // atomic replace on same volume
    }

    private void EnsureUnderRoot(string fullPath)
    {
        var root = Path.GetFullPath(RootPath);
        var full = Path.GetFullPath(fullPath);
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new AcademicValidationException("Đường dẫn tệp không hợp lệ.");
    }

    private static void TryDelete(string path) { try { File.Delete(path); } catch { /* best effort cleanup */ } }

    private static void ValidateSignature(string extension, ReadOnlySpan<byte> header)
    {
        bool ok = extension switch
        {
            ".pdf" => header.Length >= 5 && header[..5].SequenceEqual("%PDF-"u8),
            ".docx" => header.Length >= 4 && header[0] == 0x50 && header[1] == 0x4B && header[2] == 0x03 && header[3] == 0x04,
            ".png" => header.Length >= 8 && header.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            ".jpg" or ".jpeg" => header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".txt" or ".md" => !header.Contains((byte)0),
            _ => false
        };
        if (!ok) throw new AcademicValidationException($"Nội dung tệp không khớp với phần mở rộng '{extension}' (kiểm tra chữ ký tệp đã thất bại).");
    }
}

public sealed class GenerationJobManifest
{
    public Guid Id { get; set; }
    public Guid CurriculumVersionId { get; set; }
    public Guid CreatedBy { get; set; }
    public bool? Blueprint { get; set; } // null only for pre-discriminator manifests
    public int? BlueprintRevision { get; set; }
    public Guid? SourceId { get; set; }
    public string? SourceHash { get; set; }
    public string? IdempotencyKey { get; set; }
    public string Status { get; set; } = "QUEUED"; // QUEUED|RUNNING|COMPLETED|FAILED|BLOCKED
    // Generation completion and academic validation are distinct. Legacy jobs have unknown status.
    public string AcademicValidationStatus { get; set; } = "UNKNOWN"; // UNKNOWN|NOT_RUN|RUNNING|ATTEMPTED|TECHNICAL_PENDING|INTERRUPTED
    public int? AcademicValidationBaseRevision { get; set; }
    public int? AcademicValidationResultRevision { get; set; }
    public string? AcademicValidationHistoryHash { get; set; }
    public string? AcademicValidationResultHistoryHash { get; set; }
    public AcademicBlockRecoveryCheckpoint? AcademicRecoveryCheckpoint { get; set; }
    public string? KnowledgeBaseName { get; set; }
    public string? ExternalBookId { get; set; }
    public string Stage { get; set; } = "QUEUED"; // QUEUED|BOOK_CREATED|PROPOSAL_CONFIRMED|SPINE_CONFIRMED|CONTENT_RETRIEVED|PERSISTED|COMPLETED|FAILED|BLOCKED|PARTIAL
    public List<string> PageIds { get; set; } = [];
    public int RepairAttempts { get; set; }
    public int CreatedDraftUnits { get; set; }
    public string? LastFailureKind { get; set; }
    public string? LastErrorCode { get; set; }
    public string? LastOperation { get; set; }
    public int? LastHttpStatus { get; set; }
    public List<BlueprintPageCheckpoint> BlueprintPageCheckpoints { get; set; } = [];
    public BlueprintLesson[]? AcademicValidationCheckpointLessons { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed record BlueprintPageCheckpoint(
    Guid FlowId,
    Guid CreatedBy,
    string PageId,
    string BookId,
    string SpineResponseSha256,
    Guid SourceId,
    string SourceHash,
    int BlueprintRevision,
    BlueprintLesson Lesson);

public class AcademicValidationException(string message) : Exception(message);
