using System.Text.Json;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpointHelpers;
using System.Security.Cryptography;
using System.Text;

namespace TPAI.Module.ExamReadiness.Academic;

public record BlueprintLesson(Guid Id, string Domain, string Topic, string Skill, string Objective, Guid[] Requires,
    string Chapter, string Title, string Body, bool Locked, Guid SourceId, string File, string Hash, string Book, string Page, string Citation);
public record BlueprintRevision(string Note, BlueprintLesson[] Lessons);
public record BlueprintEdit(int Revision, Guid SourceId, Guid? Target, string? Feedback, BlueprintLesson[]? Lessons);
public record FlowRow(Guid Id, Guid OwnerId, Guid SchoolId, Guid TrackId, Guid? CurriculumId, string Subject, byte Grade,
    int Revision, string History, DateTime CreatedAt, DateTime? ApprovedAt, DateTime? PublishedAt);

public static class BlueprintBook
{
    public static void Validate(BlueprintLesson[] rows)
    {
        if (rows.Length is 0 or > 100 || rows.Any(r => r is null || r.Id == Guid.Empty || r.Requires == null ||
            !NonEmpty(r.Domain, 150) || !NonEmpty(r.Topic, 150) || !NonEmpty(r.Skill, 200) || !NonEmpty(r.Objective, 1000) ||
            !NonEmpty(r.Chapter, 500) || !NonEmpty(r.Title, 250) || !NonEmpty(r.Body, 100000) || r.Body.Trim().Length < 150 ||
            !NonEmpty(r.Book, 256) || !NonEmpty(r.Page, 256) || r.SourceId == Guid.Empty))
            throw new AcademicValidationException("Cần 1–100 bài đủ thông tin, mỗi bài tối thiểu 150 ký tự.");
        if (rows.DistinctBy(x => x.Id).Count() != rows.Length ||
           rows.DistinctBy(x => (x.Domain.Trim().ToUpperInvariant(), x.Topic.Trim().ToUpperInvariant(), x.Skill.Trim().ToUpperInvariant())).Count() != rows.Length)
            throw new AcademicValidationException("Mã bài hoặc kỹ năng trong cùng chủ đề bị trùng.");
        var edges = new List<(Guid, Guid)>();
        foreach (var r in rows)
            foreach (var parent in r.Requires)
            {
                if (!rows.Any(x => x.Id == parent) || parent == r.Id || edges.Contains((r.Id, parent)) || SkillGraph.WouldCreateCycle(r.Id, parent, edges))
                    throw new AcademicValidationException("Quan hệ tiên quyết bị trùng, thiếu bài hoặc tạo vòng lặp.");
                edges.Add((r.Id, parent));
            }
    }

    public static BlueprintLesson[] Merge(BlueprintLesson[] before, BlueprintLesson[] edits)
    {
        if (before.Length != edits.Length) throw new AcademicValidationException("Danh sách bài đã thay đổi.");
        var result = before.Zip(edits, (old, next) =>
        {
            if (next == null || old.Id != next.Id) throw new AcademicValidationException("Sai mã bài.");
            if (old.Locked) return old with { Locked = next.Locked };
            return old with
            {
                Domain = next.Domain.Trim(),
                Topic = next.Topic.Trim(),
                Skill = next.Skill.Trim(),
                Objective = next.Objective.Trim(),
                Requires = next.Requires,
                Chapter = next.Chapter.Trim(),
                Title = next.Title.Trim(),
                Body = next.Body,
                Locked = next.Locked
            };
        }).ToArray();
        Validate(result);
        return result;
    }

    public static async Task<StagedSourceManifest> Source(SourceStagingService staging, Guid id, Guid actor, CancellationToken ct)
    {
        var m = await staging.GetAsync(id, ct);
        if (m is null || m.UploadedBy != actor || m.LearningMaterialId != null || m.Status != "INDEXED" ||
            !m.UpstreamUploadConfirmed || m.KnowledgeBaseName != $"tpai-{id:N}")
            throw new AcademicValidationException("Nguồn chưa lập chỉ mục độc lập, đã liên kết hoặc thuộc quản lý khác.");
        await VerifyFile(staging, m, m.Sha256, ct);
        return m;
    }

    public static async Task VerifyFile(SourceStagingService staging, StagedSourceManifest m, string hash, CancellationToken ct)
    {
        await using var file = File.OpenRead(staging.GetStoredFilePath(m));
        if (!Convert.ToHexString(await SHA256.HashDataAsync(file, ct)).Equals(hash, StringComparison.OrdinalIgnoreCase))
            throw new AcademicValidationException("Tệp đã thay đổi sau khi lập chỉ mục.");
    }

    private static string Field(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    private static string[] Strings(JsonElement el, string name) =>
        el.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Select(x => x.GetString()!).ToArray() : [];

    public static async Task<BlueprintLesson[]> Generate(FlowRow flow, BlueprintLesson[] previous, BlueprintEdit change,
        SourceStagingService staging, IAcademicSourceIngestionPort ingestion, IAcademicContentGenerationPort ai, CancellationToken ct)
    {
        var target = previous.FirstOrDefault(x => x.Id == change.Target);
        if (change.Target != null && (target == null || target.Locked || !NonEmpty(change.Feedback, 2000)))
            throw new AcademicValidationException("Chọn bài chưa khóa và nhập yêu cầu chỉnh sửa.");
        if (target == null && previous.Any(x => x.SourceId == change.SourceId))
            throw new AcademicValidationException("Nguồn này đã có trong bản thiết kế.");
        var m = await Source(staging, target?.SourceId ?? change.SourceId, flow.OwnerId, ct);
        if (m.FlowId != flow.Id) throw new AcademicValidationException("Nguồn không thuộc hồ sơ.");
        var prompt = $"Soạn bài môn {flow.Subject} lớp {flow.Grade} dựa trên tài liệu, có mục tiêu, kiến thức, ví dụ và dẫn nguồn. Không suy diễn quy chế tuyển sinh.";
        if (target != null) prompt += $" Chỉ viết lại một bài {target.Title}. Nội dung hiện tại: {target.Body[..Math.Min(4000, target.Body.Length)]}. Yêu cầu: {change.Feedback}";
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{flow.Revision}/{target?.Id}/{m.Id}/{prompt}")));
        var job = await staging.CreateJobAsync(flow.Id, flow.OwnerId, key, ct);
        try
        {
            job.Status = "RUNNING"; job.LastError = null; job.KnowledgeBaseName = m.KnowledgeBaseName;
            await staging.SaveJobAsync(job, ct);
            if (!(await ingestion.GetKnowledgeHealthAsync(ct)).Healthy || !(await ai.GetBooksHealthAsync(ct)).Healthy)
                throw new AcademicValidationException("DeepTutor chưa sẵn sàng. Kiểm tra dịch vụ rồi thử lại.");
            JsonElement created = default;
            if (job.ExternalBookId == null)
            {
                created = await ai.CreateBookAsync([m.KnowledgeBaseName!], prompt, "vi", ct);
                var id = Field(created, "book_id");
                if (id == "" && created.TryGetProperty("book", out var b)) id = Field(b, "id");
                if (id == "") id = Field(created, "id");
                if (!NonEmpty(id, 256)) throw new AcademicValidationException("DeepTutor thiếu mã sách.");
                job.ExternalBookId = id; job.Stage = "BOOK_CREATED";
                await staging.SaveJobAsync(job, ct);
            }
            var book = job.ExternalBookId;
            if (job.Stage == "BOOK_CREATED")
            {
                if (created.ValueKind == JsonValueKind.Undefined) created = await ai.GetBookAsync(book, ct) ?? default;
                if (!created.TryGetProperty("proposal", out var proposal)) proposal = created.GetProperty("book").GetProperty("proposal");
                await ai.ConfirmProposalAsync(book, proposal, ct);
                job.Stage = "PROPOSAL_CONFIRMED"; await staging.SaveJobAsync(job, ct);
            }
            if (job.Stage == "PROPOSAL_CONFIRMED")
            {
                await ai.ConfirmSpineAsync(book, null, ct);
                job.Stage = "SPINE_CONFIRMED"; await staging.SaveJobAsync(job, ct);
            }
            var spine = await ai.GetSpineAsync(book, ct) ?? throw new AcademicValidationException("Chưa có cấu trúc sách.");
            // The engine inserts a reading guide ahead of the substantive chapters.
            var chapters = spine.GetProperty("spine").GetProperty("chapters").EnumerateArray()
                .Where(ch => Field(ch, "content_type") != "overview").ToArray();
            if (chapters.Length == 0) throw new AcademicValidationException("Chưa có chương học ngoài trang hướng dẫn.");
            var pages = chapters.SelectMany(ch => Strings(ch, "page_ids").Select(page => (ch, page))).ToArray();
            if (pages.Length == 0)
            {
                var snapshot = await ai.GetBookAsync(book, ct) ?? throw new AcademicValidationException("Thiếu trang sách.");
                pages = BookContentExtractor.EnumeratePages(snapshot).Select(p => (chapters.First(c => Field(c, "id") == p.ChapterId), p.PageId)).ToArray();
            }
            if (pages.Length is 0 or > 100) throw new AcademicValidationException("Sách cần từ 1 đến 100 trang bài học.");
            job.PageIds = pages.Select(x => x.page).ToList();
            var ids = pages.ToDictionary(x => x.page, _ => Guid.NewGuid());
            var rows = new List<BlueprintLesson>();
            foreach (var (ch, page) in pages)
            {
                var json = await ai.GetPageAsync(book, page, ct);
                if (json == null || (json.Value.TryGetProperty("page", out var raw) && Field(raw, "status") != "ready") || BookContentExtractor.ExtractLessons(json.Value).First().BodyText.Length < 150)
                    json = await ai.CompilePageAsync(book, page, ct);
                var lesson = BookContentExtractor.ExtractLessons(json.Value).First();
                var payload = json.Value.TryGetProperty("page", out var inner) ? inner : json.Value;
                if (Field(payload, "status") != "ready")
                    throw new AcademicValidationException("Trang DeepTutor chưa hoàn tất hoặc chỉ sinh được một phần. Thử lại để tiếp tục.");
                if (Field(payload, "id") != page || Field(payload, "book_id") != book || Field(payload, "chapter_id") != Field(ch, "id"))
                    throw new AcademicValidationException("Trang không khớp sách hoặc chương DeepTutor.");
                var chapter = Field(ch, "title");
                var goals = Strings(payload, "learning_objectives");
                if (goals.Length == 0) goals = Strings(ch, "learning_objectives");
                var objective = goals.Length == 0 ? lesson.Title : string.Join("\n", goals);
                var requires = Strings(ch, "prerequisites").Select(reference =>
                {
                    var referenced = chapters.Where(c => Field(c, "id") == reference).ToArray();
                    if (referenced.Length == 0)
                        referenced = chapters.Where(c => Field(c, "title").Trim().Equals(reference.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (referenced.Length != 1) throw new AcademicValidationException("Không xác định duy nhất chương tiên quyết: " + reference);
                    return ids[pages.Last(x => Field(x.ch, "id") == Field(referenced[0], "id")).page];
                }).ToArray();
                var anchors = BookContentExtractor.ExtractLessons(ch).First().Citations;
                if (ch.TryGetProperty("source_anchors", out var refs) && refs.ValueKind == JsonValueKind.Array &&
                    refs.EnumerateArray().Any(r => Field(r, "kind") == "kb" &&
                        (Field(r, "kb_name").Length > 0 ? Field(r, "kb_name") != m.KnowledgeBaseName :
                        Field(r, "ref").StartsWith("tpai-") && Field(r, "ref") != m.KnowledgeBaseName)))
                    throw new AcademicValidationException("Chương tham chiếu KB ngoài tài liệu đã chọn.");
                var citation = string.Join(" • ", lesson.Citations.Concat(anchors).Distinct()
                    .Where(value => value != m.KnowledgeBaseName).Take(4));
                if (citation.Length == 0) citation = "Chỉ xác định được tài liệu và trang sách AI, chưa xác minh số trang gốc.";
                var skill = goals.FirstOrDefault() is { Length: > 0 and <= 200 } goal ? goal : lesson.Title;
                var row = new BlueprintLesson(ids[page], chapter, lesson.Title, skill, objective,
                    requires, chapter, lesson.Title, lesson.BodyText, false, m.Id, m.OriginalFileName, m.Sha256, book, page, citation);
                if (target != null)
                {
                    rows.AddRange(previous.Select(x => x.Id == target.Id ? row with { Id = x.Id, Requires = x.Requires, Domain = x.Domain, Chapter = x.Chapter } : x));
                    break;
                }
                rows.Add(row);
            }
            var result = target == null ? [.. previous, .. rows] : rows.ToArray();
            Validate(result);
            job.Stage = "CONTENT_RETRIEVED"; job.Status = "COMPLETED"; await staging.SaveJobAsync(job, ct);
            return result;
        }
        catch (Exception ex)
        {
            job.Status = ex is DeepTutorConfigurationException ? "BLOCKED" : "FAILED";
            job.LastError = ex is AcademicValidationException ? ex.Message : "DeepTutor chưa cung cấp đủ nội dung hợp lệ.";
            await staging.SaveJobAsync(job, CancellationToken.None);
            throw;
        }
    }
}
