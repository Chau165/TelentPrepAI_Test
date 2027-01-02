using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.Learning.Domain;
using TPAI.Module.Learning.Infrastructure;
using Xunit;

namespace TPAI.Tests;

public sealed class AcademicIntegrityRepairTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private static readonly Guid Manager = Guid.Parse("b11b8a4a-d3ab-4e63-bb3a-67ab987c1122");
    private static readonly DateTime ReviewedAt = new(2026, 12, 22, 8, 0, 0, DateTimeKind.Utc);

    private sealed record ManifestFixture(string Provenance, ManifestMath MathSystem, ManifestPhysics PhysicsOhm);
    private sealed record ManifestMath(string Subject, int PdfPage, string[] SourceLines, string[] CoveredBlocks,
        string[] TransformedBlocks, string[] MissingBlocks);
    private sealed record ManifestPhysics(string Subject, int PdfPage, string[] SourceLines, string[] CoveredBlocks);
    private sealed record DuplicationFixture(string Provenance, DuplicationPhysics PhysicsCircuit);
    private sealed record DuplicationPhysics(string Subject, Guid SourceId, string Book, string Hash,
        Dictionary<string, string> Blocks);
    private sealed record ProvenanceFixture(string Provenance, Guid SourceId, string SourceHash, string Excerpt,
        string Snippet, string DerivedText, string ParaphrasedText, string AiEnrichmentText, string UnverifiedText);

    private static T Fixture<T>(string name) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name)), WebJson)!;

    private static ManifestFixture Manifest() => Fixture<ManifestFixture>("academic-integrity-manifest-cases.json");
    private static DuplicationFixture Duplication() => Fixture<DuplicationFixture>("academic-integrity-duplication-cases.json");
    private static ProvenanceFixture Provenance() => Fixture<ProvenanceFixture>("academic-integrity-provenance-cases.json");

    private static JsonElement Json(string value) => JsonDocument.Parse(value).RootElement.Clone();

    private static BlueprintLesson Lesson(string title, string chapter, string page, string body, string book = "book-1",
        string hash = "hash-1", Guid? sourceId = null, params LessonBlock[] blocks) => new(
        Guid.NewGuid(), "Đại số", "Chủ đề", "Kỹ năng", "Mục tiêu", [], chapter, title, body.Length >= 150 ? body : body + new string(' ', Math.Max(0, 150 - body.Length)),
        false, sourceId ?? Guid.NewGuid(), "source.pdf", hash, book, page, "SGK trang 1")
    {
        SchemaVersion = 1,
        Blocks = blocks,
        TaxonomyStatus = "APPROVED",
        TaxonomyReviewedBy = Manager,
        TaxonomyReviewedAt = ReviewedAt,
        TaxonomyReviewNote = "Đã đối chiếu taxonomy."
    };

    private static LessonBlock Block(string id, string text, string payload = "{}") =>
        new(id, "text", "ready", "", Json(payload), [], text, null);

    [Fact]
    public void Spine_validation_blocks_duplicate_pages_but_keeps_missing_objectives_as_diagnostic()
    {
        var duplicate = Json("""
        {"book_id":"bk_1","chapters":[
          {"id":"ch1","title":"Chương 1","content_type":"chapter","page_ids":["p1"],"learning_objectives":[]},
          {"id":"ch2","title":"Chương 2","content_type":"chapter","page_ids":["p1"],"learning_objectives":["Mục tiêu"]}
        ]}
        """);
        var duplicateSpine = DeepTutorContractNormalizer.NormalizeSpine(duplicate, "bk_1");
        var error = Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ValidateSpineForConfirmation(duplicateSpine));
        Assert.Equal("SPINE_PAGE_DUPLICATE", error.Code);

        var missingObjectives = Json("""
        {"book_id":"bk_1","chapters":[
          {"id":"ch1","title":"Chương 1","content_type":"chapter","page_ids":["p1"]}
        ]}
        """);
        var spine = DeepTutorContractNormalizer.NormalizeSpine(missingObjectives, "bk_1");
        DeepTutorContractNormalizer.ValidateSpineForConfirmation(spine);

        Assert.Equal("1.7.7", spine.ContractVersion);
        Assert.Equal(64, spine.ResponseSha256.Length);
        Assert.Equal(DeepTutorFieldState.Missing, spine.Chapters[0].LearningObjectives.State);
        Assert.Contains(spine.Chapters[0].ValidationIssues, issue => issue.Code == "CHAPTER_OBJECTIVES_MISSING");
        Assert.Single(spine.Diagnostics);
        Assert.Equal(DeepTutorFieldState.Missing, spine.Diagnostics[0].ObjectivesState);
        Assert.Empty(spine.Chapters[0].LearningObjectives.Values);
    }

    [Theory]
    [InlineData("bk_64730d34da", "Hàm số y = ax² và đồ thị", "Phương trình bậc hai và biệt thức Δ", "Hệ thức Vi-ét")]
    [InlineData("bk_bce147ac3d", "Reading Comprehension — School Day", "Grammar — Passive Voice", "Vocabulary Review")]
    public void Proposed_spine_allows_empty_page_ids_while_confirmed_spine_requires_them(
        string bookId, string title1, string title2, string title3)
    {
        var proposed = Json($$$"""
        {"spine":{"book_id":"{{{bookId}}}","chapters":[
          {"id":"ch_1","title":"{{{title1}}}","content_type":"concept","page_ids":[],"prerequisites":[],"prerequisite_ids":[]},
          {"id":"ch_2","title":"{{{title2}}}","content_type":"concept","page_ids":[],"prerequisites":[],"prerequisite_ids":[]},
          {"id":"ch_3","title":"{{{title3}}}","content_type":"practice","page_ids":[],"prerequisites":[],"prerequisite_ids":["ch_2"]}
        ]}}
        """);
        var proposedContract = DeepTutorContractNormalizer.NormalizeSpine(proposed, bookId);
        DeepTutorContractNormalizer.ValidateProposedSpine(proposedContract);
        var confirmErr = Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ValidateSpineForConfirmation(proposedContract));
        Assert.Equal("SPINE_SHAPE_INVALID", confirmErr.Code);

        var confirmed = Json($$$"""
        {"spine":{"book_id":"{{{bookId}}}","chapters":[
          {"id":"ch_0","title":"Cách đọc cuốn sách này","content_type":"overview","page_ids":["pg_0"],"prerequisites":[],"prerequisite_ids":[]},
          {"id":"ch_1","title":"{{{title1}}}","content_type":"concept","page_ids":["pg_1"],"prerequisites":[],"prerequisite_ids":[]},
          {"id":"ch_2","title":"{{{title2}}}","content_type":"concept","page_ids":["pg_2"],"prerequisites":[],"prerequisite_ids":[]},
          {"id":"ch_3","title":"{{{title3}}}","content_type":"practice","page_ids":["pg_3"],"prerequisites":[],"prerequisite_ids":["ch_2"]}
        ]}}
        """);
        var confirmedContract = DeepTutorContractNormalizer.NormalizeSpine(confirmed, bookId);
        DeepTutorContractNormalizer.ValidateSpineForConfirmation(confirmedContract);
    }

    [Fact]
    public void Proposed_spine_still_rejects_genuinely_invalid_structures()
    {
        var empty = DeepTutorContractNormalizer.NormalizeSpine(Json("""{"spine":{"book_id":"bk_1","chapters":[]}}"""), "bk_1");
        Assert.Equal("SPINE_SHAPE_INVALID", Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ValidateProposedSpine(empty)).Code);

        var overviewOnly = DeepTutorContractNormalizer.NormalizeSpine(Json("""
        {"spine":{"book_id":"bk_1","chapters":[{"id":"ch_0","title":"Hướng dẫn","content_type":"overview","page_ids":[]}]}}
        """), "bk_1");
        Assert.Equal("SPINE_CHAPTER_MISSING", Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ValidateProposedSpine(overviewOnly)).Code);

        var duplicateChapterId = DeepTutorContractNormalizer.NormalizeSpine(Json("""
        {"spine":{"book_id":"bk_1","chapters":[
          {"id":"ch_1","title":"Chương A","content_type":"concept","page_ids":[]},
          {"id":"ch_1","title":"Chương B","content_type":"concept","page_ids":[]}
        ]}}
        """), "bk_1");
        Assert.Equal("SPINE_SHAPE_INVALID", Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ValidateProposedSpine(duplicateChapterId)).Code);

        var longTitle = new string('A', 151);
        var badTitle = DeepTutorContractNormalizer.NormalizeSpine(Json($$$"""
        {"spine":{"book_id":"bk_1","chapters":[{"id":"ch_1","title":"{{{longTitle}}}","content_type":"concept","page_ids":[]}]}}
        """), "bk_1");
        Assert.Equal("SPINE_SHAPE_INVALID", Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ValidateProposedSpine(badTitle)).Code);

        var duplicatePages = DeepTutorContractNormalizer.NormalizeSpine(Json("""
        {"spine":{"book_id":"bk_1","chapters":[
          {"id":"ch_1","title":"Chương A","content_type":"concept","page_ids":["pg_1"]},
          {"id":"ch_2","title":"Chương B","content_type":"concept","page_ids":["pg_1"]}
        ]}}
        """), "bk_1");
        Assert.Equal("SPINE_PAGE_DUPLICATE", Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ValidateProposedSpine(duplicatePages)).Code);
    }

    [Fact]
    public void Resolve_chapter_prerequisites_handles_bk_75536e1775_covers_alias_and_non_math_fixtures()
    {
        // Scenario A: exact structure from failed book bk_75536e1775
        var mathSpine = DeepTutorContractNormalizer.NormalizeSpine(Json("""
        {"spine":{"book_id":"bk_75536e1775","chapters":[
          {"id":"ch_b309bfc4b6","title":"Cách đọc cuốn sách này","content_type":"overview","page_ids":["pg_257e40d2d8"],"prerequisites":[],"prerequisite_ids":[]},
          {"id":"ch_467dcb90fd","title":"Hàm số y = ax²","content_type":"practice","page_ids":["pg_1fd611e6db"],"prerequisites":[],"prerequisite_ids":[],"covers":["ham_so_bac_hai"]},
          {"id":"ch_c48db412e5","title":"Phương trình bậc hai một ẩn","content_type":"derivation","page_ids":["pg_4e3e7d4318"],"prerequisites":[],"prerequisite_ids":[],"covers":["phuong_trinh_bac_hai"]},
          {"id":"ch_52fd828fd2","title":"Hệ thức Vi-ét","content_type":"derivation","page_ids":["pg_585ddf2331"],"prerequisites":["phuong_trinh_bac_hai"],"prerequisite_ids":[],"covers":["he_thuc_viet"]},
          {"id":"ch_57198fee10","title":"Giải hệ phương trình","content_type":"practice","page_ids":["pg_c1b18e6319"],"prerequisites":["phuong-trinh-bac-hai-mot-an"],"prerequisite_ids":[],"covers":["he_phuong_trinh","kiem_tra_loi_giai"]}
        ]}}
        """), "bk_75536e1775");
        var mathResolved = DeepTutorContractNormalizer.ResolveChapterPrerequisites(mathSpine, [
            ("ch_467dcb90fd", "pg_1fd611e6db"),
            ("ch_c48db412e5", "pg_4e3e7d4318"),
            ("ch_52fd828fd2", "pg_585ddf2331"),
            ("ch_57198fee10", "pg_c1b18e6319")
        ]);
        Assert.Equal(["pg_4e3e7d4318"], mathResolved["ch_52fd828fd2"]);
        Assert.Equal(["pg_4e3e7d4318"], mathResolved["ch_57198fee10"]);
        Assert.Empty(mathResolved["ch_467dcb90fd"]);

        // Scenario E: Biology 9 (prerequisite_ids precedence) + English 9 (non-math covers alias)
        var bioSpine = DeepTutorContractNormalizer.NormalizeSpine(Json("""
        {"spine":{"book_id":"bk_c378117f3f","chapters":[
          {"id":"ch_b886d15aa1","title":"Alen và ký hiệu trội, lặn","content_type":"concept","page_ids":["pg_b1"],"prerequisites":[],"prerequisite_ids":[],"covers":["alen"]},
          {"id":"ch_ed665375a1","title":"Kiểu gen và giao tử","content_type":"concept","page_ids":["pg_b2"],"prerequisites":["Alen và ký hiệu trội, lặn"],"prerequisite_ids":["ch_b886d15aa1"],"covers":["kieu_gen"]},
          {"id":"ch_830266c554","title":"Các phép lai trong nguồn","content_type":"concept","page_ids":["pg_b3"],"prerequisites":["Kiểu gen và giao tử"],"prerequisite_ids":["ch_ed665375a1"],"covers":["phep_lai"]},
          {"id":"ch_f13eea3a85","title":"Tính tỉ lệ kiểu gen đời con","content_type":"concept","page_ids":["pg_b4"],"prerequisites":["Các phép lai trong nguồn"],"prerequisite_ids":["ch_ed665375a1","ch_830266c554"],"covers":["ti_le_kieu_gen"]}
        ]}}
        """), "bk_c378117f3f");
        var bioResolved = DeepTutorContractNormalizer.ResolveChapterPrerequisites(bioSpine, [
            ("ch_b886d15aa1", "pg_b1"), ("ch_ed665375a1", "pg_b2"), ("ch_830266c554", "pg_b3"), ("ch_f13eea3a85", "pg_b4")
        ]);
        Assert.Equal(["pg_b2", "pg_b3"], bioResolved["ch_f13eea3a85"]);

        var engSpine = DeepTutorContractNormalizer.NormalizeSpine(Json("""
        {"spine":{"book_id":"bk_en9","chapters":[
          {"id":"ch_g","title":"Passive Voice","content_type":"concept","page_ids":["pg_g"],"prerequisites":[],"covers":["passive_voice"]},
          {"id":"ch_r","title":"Grammar Review","content_type":"practice","page_ids":["pg_r"],"prerequisites":["passive_voice"],"covers":["review"]}
        ]}}
        """), "bk_en9");
        var engResolved = DeepTutorContractNormalizer.ResolveChapterPrerequisites(engSpine, [("ch_g", "pg_g"), ("ch_r", "pg_r")]);
        Assert.Equal(["pg_g"], engResolved["ch_r"]);
    }

    [Fact]
    public void Resolve_chapter_prerequisites_rejects_missing_ambiguous_overview_self_cycle_and_missing_page()
    {
        var staleId = DeepTutorContractNormalizer.NormalizeSpine(Json("""
        {"spine":{"book_id":"bk_1","chapters":[
          {"id":"ch_1","title":"A","content_type":"concept","page_ids":["p1"],"prerequisites":["ch_deleted_999"]}
        ]}}
        """), "bk_1");
        var missingIdEx = Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ResolveChapterPrerequisites(staleId, [("ch_1", "p1")]));
        Assert.Equal("CHAPTER_PREREQUISITE_MISSING", missingIdEx.Code);
        Assert.Contains("stale_or_unknown_chapter_id", missingIdEx.Diagnostic);

        var ambiguous = DeepTutorContractNormalizer.NormalizeSpine(Json("""
        {"spine":{"book_id":"bk_1","chapters":[
          {"id":"ch_1","title":"Chương A","content_type":"concept","page_ids":["p1"],"covers":["ham_so"]},
          {"id":"ch_2","title":"Chương B","content_type":"concept","page_ids":["p2"],"covers":["ham_so"]},
          {"id":"ch_3","title":"Chương C","content_type":"concept","page_ids":["p3"],"prerequisites":["ham_so"]}
        ]}}
        """), "bk_1");
        var ambEx = Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ResolveChapterPrerequisites(ambiguous, [("ch_1", "p1"), ("ch_2", "p2"), ("ch_3", "p3")]));
        Assert.Equal("CHAPTER_PREREQUISITE_AMBIGUOUS", ambEx.Code);
        Assert.Contains("matchCount=2", ambEx.Diagnostic);

        var overviewTarget = DeepTutorContractNormalizer.NormalizeSpine(Json("""
        {"spine":{"book_id":"bk_1","chapters":[
          {"id":"ch_0","title":"Hướng dẫn","content_type":"overview","page_ids":["p0"]},
          {"id":"ch_1","title":"Chương A","content_type":"concept","page_ids":["p1"],"prerequisites":["ch_0"]}
        ]}}
        """), "bk_1");
        Assert.Equal("CHAPTER_PREREQUISITE_INVALID", Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ResolveChapterPrerequisites(overviewTarget, [("ch_1", "p1")])).Code);

        var selfRef = DeepTutorContractNormalizer.NormalizeSpine(Json("""
        {"spine":{"book_id":"bk_1","chapters":[
          {"id":"ch_1","title":"Chương A","content_type":"concept","page_ids":["p1"],"covers":["slug_a"],"prerequisites":["slug_a"]}
        ]}}
        """), "bk_1");
        Assert.Equal("CHAPTER_PREREQUISITE_SELF", Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ResolveChapterPrerequisites(selfRef, [("ch_1", "p1")])).Code);

        var cycle = DeepTutorContractNormalizer.NormalizeSpine(Json("""
        {"spine":{"book_id":"bk_1","chapters":[
          {"id":"ch_1","title":"Chương A","content_type":"concept","page_ids":["p1"],"prerequisite_ids":["ch_2"]},
          {"id":"ch_2","title":"Chương B","content_type":"concept","page_ids":["p2"],"prerequisite_ids":["ch_1"]}
        ]}}
        """), "bk_1");
        Assert.Equal("CHAPTER_PREREQUISITE_CYCLE", Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ResolveChapterPrerequisites(cycle, [("ch_1", "p1"), ("ch_2", "p2")])).Code);

        var missingPage = DeepTutorContractNormalizer.NormalizeSpine(Json("""
        {"spine":{"book_id":"bk_1","chapters":[
          {"id":"ch_1","title":"Chương A","content_type":"concept","page_ids":["p1"]},
          {"id":"ch_2","title":"Chương B","content_type":"concept","page_ids":["p2"],"prerequisite_ids":["ch_1"]}
        ]}}
        """), "bk_1");
        Assert.Equal("CHAPTER_PREREQUISITE_PAGE_MISSING", Assert.Throws<DeepTutorContractException>(() =>
            DeepTutorContractNormalizer.ResolveChapterPrerequisites(missingPage, [("ch_2", "p2")])).Code);
    }

    [Fact]
    public void Provenance_keeps_raw_hashes_provider_version_and_field_states()
    {
        var rawSpine = string.Concat(Enumerable.Repeat("ab", 32));
        var rawPage = string.Concat(Enumerable.Repeat("cd", 32));
        var contentSpine = string.Concat(Enumerable.Repeat("ef", 32));
        var contentPage = string.Concat(Enumerable.Repeat("01", 32));
        var provenance = new DeepTutorPageProvenance("1.2", rawSpine, rawPage, contentSpine, contentPage)
        {
            ProviderName = "DeepTutor",
            ProviderVersion = "1.7.7",
            SourceId = Guid.NewGuid().ToString("D"),
            BookId = "bk_1",
            PageId = "p1",
            ChapterId = "ch1",
            Revision = "3",
            ChapterObjectivesState = DeepTutorFieldState.Missing,
            PageObjectivesState = DeepTutorFieldState.Malformed,
            ChapterAnchorsState = DeepTutorFieldState.Empty,
            PageAnchorsState = DeepTutorFieldState.Populated,
            BlockAnchorsState = DeepTutorFieldState.Unsupported,
            ValidationDiagnostics = ["CHAPTER_OBJECTIVES_MISSING", "PAGE_OBJECTIVES_MALFORMED"]
        };
        var json = JsonSerializer.Serialize(provenance, WebJson);
        var restored = JsonSerializer.Deserialize<DeepTutorPageProvenance>(json, WebJson)!;

        Assert.Equal(rawSpine, restored.SpineResponseSha256);
        Assert.Equal(rawPage, restored.PageResponseSha256);
        Assert.Equal(contentSpine, restored.ContentSpineResponseSha256);
        Assert.Equal(contentPage, restored.ContentPageResponseSha256);
        Assert.Equal("DeepTutor", restored.ProviderName);
        Assert.Equal("1.7.7", restored.ProviderVersion);
        Assert.Equal("3", restored.Revision);
        Assert.Equal(DeepTutorFieldState.Malformed, restored.PageObjectivesState);
        Assert.Equal(DeepTutorFieldState.Unsupported, restored.BlockAnchorsState);
        Assert.Equal(["CHAPTER_OBJECTIVES_MISSING", "PAGE_OBJECTIVES_MALFORMED"], restored.ValidationDiagnostics);

        var lesson = Lesson("Bài", "Chương 1", "1", "Nội dung " + new string('x', 200)) with
        {
            DeepTutorProvenance = provenance
        };
        var claim = BlueprintBook.ClaimsForReview(lesson).Single();
        Assert.Equal("DeepTutor", claim.ProviderName);
        Assert.Equal("1.7.7", claim.ProviderVersion);
        Assert.NotEmpty(claim.EvidencePointers);
    }

    [Fact]
    public void Protected_tokens_keep_linear_system_and_ohm_numbers_units_answers()
    {
        var fixture = Manifest();
        var mathLine = SourceCoverageManifest.ProtectedTokens(fixture.MathSystem.SourceLines[0]);
        Assert.Contains("EQ:2x+3y=210", mathLine);
        Assert.Contains("EQ:3x+2y=240", mathLine);

        var answerLine = SourceCoverageManifest.ProtectedTokens(fixture.MathSystem.SourceLines[2]);
        Assert.Contains("EQ:x=60", answerLine);
        Assert.Contains("EQ:y=30", answerLine);

        var physicsLine1 = SourceCoverageManifest.ProtectedTokens(fixture.PhysicsOhm.SourceLines[0]);
        Assert.Contains(physicsLine1, token => token.StartsWith("EQ:i=0.2", StringComparison.Ordinal));
        Assert.Contains(physicsLine1, token => token.StartsWith("EQ:r=40", StringComparison.Ordinal));
        Assert.Contains("UNIT:0.2:a", physicsLine1);
        Assert.Contains("UNIT:40:ohm", physicsLine1);

        var physicsLine2 = SourceCoverageManifest.ProtectedTokens(fixture.PhysicsOhm.SourceLines[1]);
        Assert.Contains(physicsLine2, token => token.Contains("0.2*40=8", StringComparison.Ordinal));
        Assert.Contains("UNIT:8:v", physicsLine2);
    }

    [Fact]
    public void Physics_parallel_resistance_keeps_both_reciprocals_across_unicode_plain_and_tex()
    {
        const string unicode = "1/Rtđ = 1/R₁ + 1/R₂";
        const string plain = "1/Rtđ = 1/R1 + 1/R2";
        const string tex = @"\frac{1}{R_{tđ}} = \frac{1}{R_1} + \frac{1}{R_2}";

        foreach (var source in new[] { unicode, plain, tex })
        {
            Assert.Equal("1/rtđ=1/r1+1/r2", SourceCoverageManifest.CompactMath(source));
            var tokens = SourceCoverageManifest.ProtectedTokens(source);
            Assert.Contains(tokens, token => token.Equals("EQ:1/rtđ=1/r1+1/r2", StringComparison.Ordinal));
        }

        var manifest = SourceCoverageManifest.BuildFromPages([unicode], new string('p', 64),
            sourceId: Guid.NewGuid().ToString("D"), bookId: "bk_physics");
        var sourceItem = Assert.Single(manifest.Items, item => item.RawText.Contains("1/Rtđ", StringComparison.Ordinal));
        var lesson = Lesson("Mạch song song", "Chương 1", "1", unicode) with
        {
            SourceId = Guid.Parse(manifest.SourceId),
            Hash = manifest.SourceHash,
            Book = manifest.BookId,
            Blocks = [new LessonBlock("formula", "text", "ready", "", default, [], tex, null)]
        };

        var evaluated = manifest.Evaluate([lesson]);
        var evaluatedItem = Assert.Single(evaluated.Items, item => item.ItemId == sourceItem.ItemId);
        Assert.DoesNotContain("EQ:1/rtđ=1/r1+1/r2", evaluatedItem.MissingProtectedTokens);
    }

    [Fact]
    public void Physics_source_units_in_tex_notation_are_not_marked_as_transformed()
    {
        const string source = "Ví dụ 2 sử dụng 0,5 A, 9 V và 18 Ω.";
        const string candidate = @"Ví dụ 2 sử dụng \(0{,}5\,\mathrm{A}\), \(9\,\mathrm{V}\) và \(18\,\Omega\).";
        var sourceId = Guid.NewGuid();
        const string sourceHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        var manifest = SourceCoverageManifest.BuildFromPages([source], sourceHash,
            sourceId: sourceId.ToString("D"), bookId: "bk_physics");
        var anchor = JsonSerializer.SerializeToElement(new
        {
            kind = "kb",
            kb_name = "fixture-kb",
            pdf_page = 1,
            snippet = source
        });
        var block = Block("b1", candidate) with { SourceAnchors = [anchor] };
        var lesson = Lesson("Định luật Ohm", "Chương 1", "p1", candidate,
            book: "bk_physics", hash: sourceHash, sourceId: sourceId, block) with
        {
            Kb = "fixture-kb",
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };

        var item = Assert.Single(manifest.Evaluate([lesson]).Items);

        Assert.Equal(SourceCoverageManifest.Partial, item.State);
        Assert.Empty(item.MissingProtectedTokens);
        Assert.Contains("p1/b1", item.CoveredByBlockIds);
    }

    [Fact]
    public void Manifest_is_versioned_stable_and_exact_blocks_remain_candidates_without_verification()
    {
        var fixture = Manifest();
        var lines = fixture.MathSystem.SourceLines
            .Select(text => new SourceExtractedLine(fixture.MathSystem.PdfPage, text,
                [new SourceSpan(10, 20, 300, 36)])).ToArray();
        var hash = string.Concat(Enumerable.Repeat("a1", 32));

        var manifest = SourceCoverageManifest.BuildFromLines(lines, 1, hash, Guid.NewGuid().ToString("D"), "bk_1");
        var again = SourceCoverageManifest.BuildFromLines(lines, 1, hash, manifest.SourceId, manifest.BookId);

        Assert.Equal("1.1", manifest.ManifestVersion);
        Assert.Equal(64, manifest.ManifestHash.Length);
        var alteredTokens = manifest.Items.Select((item, index) => index == 0
            ? item with { ProtectedTokens = [.. item.ProtectedTokens, "EQ:x=999"] } : item).ToArray();
        Assert.NotEqual(manifest.ManifestHash, SourceCoverageManifest.ComputeManifestHash(
            manifest.ManifestVersion, manifest.SourceHash, alteredTokens));
        Assert.Equal(manifest.Items.Select(item => item.ItemId), again.Items.Select(item => item.ItemId));
        Assert.All(manifest.Items, item =>
        {
            Assert.StartsWith("src-", item.ItemId);
            Assert.Equal(fixture.MathSystem.PdfPage, item.PdfPage);
            Assert.NotEmpty(item.RawText);
            Assert.NotEmpty(item.NormalizedText);
            Assert.NotEmpty(item.ContentHash);
            Assert.NotEmpty(item.Spans);
        });
        Assert.Contains(manifest.Items, item => item.ContentType == "EXAMPLE");
        Assert.Contains(manifest.Items, item => item.ContentType == "ANSWER");
        Assert.Contains(manifest.Items, item => item.ContentType == "EQUATION");
        Assert.All(manifest.Items, item => Assert.Equal("MISSING", item.State));

        var lesson = ManifestLesson(fixture.MathSystem.CoveredBlocks);
        var evaluated = manifest.Evaluate([lesson]);

        Assert.All(evaluated.Items, item => Assert.Equal(SourceCoverageManifest.Partial, item.State));
        Assert.Equal(evaluated.Items.Length, evaluated.RegenerateProposals.Length);
        Assert.Equal(manifest.ManifestHash, evaluated.ManifestHash);
        // Evaluating never mutates the sealed manifest read model.
        Assert.All(manifest.Items, item => Assert.Equal("MISSING", item.State));
    }

    [Fact]
    public void Manifest_flags_transformed_answer_and_creates_controlled_regenerate_proposal()
    {
        var fixture = Manifest();
        var lines = fixture.MathSystem.SourceLines
            .Select(text => new SourceExtractedLine(fixture.MathSystem.PdfPage, text)).ToArray();
        var manifest = SourceCoverageManifest.BuildFromLines(lines, 1, new string('b', 64),
            Guid.NewGuid().ToString("D"), "bk_1");
        var answerItem = manifest.Items.Single(item => item.RawText.Contains("x = 60", StringComparison.Ordinal));

        var evaluated = manifest.Evaluate([ManifestLesson(fixture.MathSystem.TransformedBlocks)]);
        var transformed = evaluated.Items.Single(item => item.ItemId == answerItem.ItemId);

        Assert.Equal(SourceCoverageManifest.Transformed, transformed.State);
        Assert.Contains("EQ:y=30", transformed.MissingProtectedTokens);
        Assert.DoesNotContain("EQ:x=60", transformed.MissingProtectedTokens);
        var proposal = Assert.Single(evaluated.RegenerateProposals, item => item.ItemId == answerItem.ItemId);
        Assert.Contains("thay đổi", proposal.Reason);
        Assert.True(proposal.RequiresManagerApproval);
        Assert.Equal("PROPOSED", proposal.Status);
        Assert.Contains("EQ:y=30", proposal.MissingProtectedTokens);
        Assert.Contains("Không tự động ghi đè", proposal.SuggestedAction);
        Assert.Equal(manifest.Items.Length, evaluated.Items.Length);
    }

    [Fact]
    public void Manifest_flags_missing_item_and_respects_audited_intentional_exclusion()
    {
        var fixture = Manifest();
        var lines = fixture.MathSystem.SourceLines
            .Select(text => new SourceExtractedLine(fixture.MathSystem.PdfPage, text)).ToArray();
        var manifest = SourceCoverageManifest.BuildFromLines(lines, 1, new string('c', 64),
            Guid.NewGuid().ToString("D"), "bk_1");
        var answerItem = manifest.Items.Single(item => item.RawText.Contains("x = 60", StringComparison.Ordinal));

        var evaluated = manifest.Evaluate([ManifestLesson(fixture.MathSystem.MissingBlocks)]);
        Assert.Equal(SourceCoverageManifest.Missing,
            evaluated.Items.Single(item => item.ItemId == answerItem.ItemId).State);
        Assert.Contains(evaluated.RegenerateProposals, item => item.ItemId == answerItem.ItemId);

        Assert.Throws<AcademicValidationException>(() =>
            SourceCoverageManifest.MarkIntentionalExclusion(manifest, answerItem.ItemId, Guid.Empty, ReviewedAt, ""));
        var excluded = SourceCoverageManifest.MarkIntentionalExclusion(manifest, answerItem.ItemId, Manager, ReviewedAt,
            "Mục này thuộc bài khác trong cùng chương.");
        var reevaluated = excluded.Evaluate([ManifestLesson(fixture.MathSystem.MissingBlocks)]);
        var kept = reevaluated.Items.Single(item => item.ItemId == answerItem.ItemId);
        Assert.Equal(SourceCoverageManifest.IntentionallyExcluded, kept.State);
        Assert.Equal(Manager, kept.ReviewedBy);
        Assert.DoesNotContain(reevaluated.RegenerateProposals, item => item.ItemId == answerItem.ItemId);
    }

    [Fact]
    public void Composite_literature_objective_retrieves_related_phrase_as_partial_not_verified_coverage()
    {
        const string objective = "Mục tiêu Nhận diện chi tiết tường minh, suy luận có căn cứ, phân biệt lời kể và lời nhân vật, viết đoạn phản hồi ngắn.";
        const string related = "Câu “Có những điều nhỏ bé nhắc ta chú ý đến thế giới quanh mình” là lời Lan viết, không phải lời kể của người kể chuyện.";
        const string unrelated = "Lan nhặt một chiếc lá rơi và đặt nó vào sổ tay.";
        const string sourceHash = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee";
        var sourceId = Guid.NewGuid();
        var manifest = SourceCoverageManifest.BuildFromPages([objective], sourceHash,
            sourceId: sourceId.ToString("D"), bookId: "bk_literature");
        var sourceItem = Assert.Single(manifest.Items);
        Assert.Equal("OBJECTIVE", sourceItem.ContentType);
        Assert.Contains("lờikể", SourceCoverageManifest.Compact(sourceItem.RawText));
        Assert.Contains("lờikể", SourceCoverageManifest.Compact(related));

        BlueprintLesson LessonWith(params LessonBlock[] blocks) =>
            Lesson("Tìm và nêu chi tiết", "Chương 1", "p1", objective, "bk_literature", sourceHash, sourceId, blocks);

        var evaluated = manifest.Evaluate([LessonWith(Block("blk_e279b1a1fc", related), Block("unrelated", unrelated))]);
        var item = Assert.Single(evaluated.Items);

        Assert.Equal(SourceCoverageManifest.Partial, item.State);
        Assert.Equal(["p1/blk_e279b1a1fc"], item.CoveredByBlockIds);
        Assert.Null(item.MachineVerification);

        var unrelatedOnly = Assert.Single(manifest.Evaluate([LessonWith(Block("unrelated", unrelated))]).Items);
        Assert.Equal(SourceCoverageManifest.Missing, unrelatedOnly.State);
        Assert.Empty(unrelatedOnly.CoveredByBlockIds);

        var conceptManifest = SourceCoverageManifest.BuildFromPages(
            ["Khái niệm: Nhận diện chi tiết tường minh, suy luận có căn cứ, phân biệt lời kể và lời nhân vật."],
            sourceHash, sourceId: sourceId.ToString("D"), bookId: "bk_literature");
        var conceptItem = Assert.Single(conceptManifest.Items);
        Assert.Equal("DEFINITION", conceptItem.ContentType);
        var nonObjective = Assert.Single(conceptManifest.Evaluate(
            [LessonWith(Block("blk_e279b1a1fc", related))]).Items);
        Assert.Equal(SourceCoverageManifest.Missing, nonObjective.State);

        var numberedManifest = SourceCoverageManifest.BuildFromPages(
            ["Skill 3: phân biệt lời kể và lời nhân vật; dùng ví dụ 5 V."],
            sourceHash, sourceId: sourceId.ToString("D"), bookId: "bk_literature");
        var numberedItem = Assert.Single(numberedManifest.Items);
        Assert.Contains("UNIT:5:v", numberedItem.ProtectedTokens);
        var numberedCandidate = Assert.Single(numberedManifest.Evaluate(
            [LessonWith(Block("blk_e279b1a1fc", related))]).Items);
        Assert.Equal(SourceCoverageManifest.Partial, numberedCandidate.State);
        Assert.Empty(numberedCandidate.MissingProtectedTokens);
    }

    [Fact]
    public void Protected_tokens_ignore_clock_ampm_and_algebraic_2a_but_keep_physical_units()
    {
        var clockTokens = SourceCoverageManifest.ProtectedTokens(
            "The garden opens at 8:00 a.m. on weekends. Minh went home at 11:30 a.m.");
        Assert.DoesNotContain(clockTokens, token => token.StartsWith("UNIT:00:", StringComparison.Ordinal));
        Assert.DoesNotContain(clockTokens, token => token.StartsWith("UNIT:30:", StringComparison.Ordinal));

        var quadraticTokens = SourceCoverageManifest.ProtectedTokens(
            "Δ = 0 Phương trình có một nghiệm kép x = -b/(2a).");
        Assert.DoesNotContain(quadraticTokens, token => token == "UNIT:2:a");

        var physicsTokens = SourceCoverageManifest.ProtectedTokens(
            "Ví dụ 2: 0,5 A khi đặt dưới 9 V, R = 18 Ω, P = 24 W, E = 100 J.");
        Assert.Contains("UNIT:0.5:a", physicsTokens);
        Assert.Contains("UNIT:9:v", physicsTokens);
        Assert.Contains("UNIT:18:ohm", physicsTokens);
        Assert.Contains("UNIT:24:w", physicsTokens);
        Assert.Contains("UNIT:100:j", physicsTokens);
    }

    [Fact]
    public void Retrieve_prioritizes_core_formulas_and_chains_multiline_source_items()
    {
        var sourceHash = new string('d', 64);
        var sourceId = Guid.NewGuid().ToString("D");
        var p4Items = new[]
        {
            "Công suất điện P = U × I, đơn vị watt (W). Với điện trở ohmic, có thể suy ra P = I²R hoặc P = U²/R.",
            "Điện năng E = P × t. Nếu P tính bằng watt và t bằng giây thì E có đơn vị joule (J). Nếu P bằng",
            "kW và t bằng giờ thì E có đơn vị kWh. 1 kWh = 3 600 000 J.",
            "Bài tập E: Một thiết bị hoạt động ở công suất 100 W trong 3 giờ. Tính điện năng theo kWh và J.",
            "Bài tập F: Một điện trở có U = 12 V và I = 2 A. Tính công suất điện."
        };
        var noise = Enumerable.Range(1, 10).Select(i =>
            $"Ghi chú ôn tập số {i}: đọc kỹ công suất điện năng thời gian đơn vị bài tập E bài tập F và giải thích từng bước chi tiết để kiểm tra.").ToArray();
        var manifest = SourceCoverageManifest.BuildFromPages(
            [string.Join("\n", [.. noise, .. p4Items])], sourceHash, sourceId: sourceId, bookId: "bk_phys");
        var anchors = new[]
        {
            JsonSerializer.SerializeToElement(new { pdf_page = 1, snippet = "[Trang 1 EXERCISE E] Bài tập E: Một thiết bị hoạt động ở công suất 100 W trong 3 giờ. Tính điện năng theo kWh và J." }),
            JsonSerializer.SerializeToElement(new { pdf_page = 1, snippet = "[Trang 1 EXERCISE F] Bài tập F: Một điện trở có U = 12 V và I = 2 A. Tính công suất điện." })
        };
        var block = Block("blk_power", "Dùng công thức P = U×I, P = I²R, P = U²/R và E = P×t để giải Bài tập E và Bài tập F.") with { SourceAnchors = anchors };

        var retrieved = AcademicAutoValidator.Retrieve(manifest, block.Text, block);
        Assert.Contains(retrieved, item => item.RawText.Contains("P = U × I", StringComparison.Ordinal));
        Assert.Contains(retrieved, item => item.RawText.Contains("Nếu P bằng", StringComparison.Ordinal));
        Assert.Contains(retrieved, item => item.RawText.Contains("1 kWh = 3 600 000 J", StringComparison.Ordinal));

        var litManifest = SourceCoverageManifest.BuildFromPages(
        [
            "Buổi sáng, sân trường còn đọng nước sau cơn mưa. Lan nhặt chiếc lá rơi bên bậc thềm, đặt vào trang\nsổ tay. Em viết: “Có những điều nhỏ bé nhắc ta chú ý đến thế giới quanh mình.”\nBài tập V2\nLan đã đặt vật gì vào sổ tay?"
        ], sourceHash, sourceId: sourceId, bookId: "bk_lit");
        var litRetrieved = AcademicAutoValidator.Retrieve(litManifest, "Lan đặt chiếc lá rơi vào trang sổ tay. Câu Lan viết là lời nhân vật.");
        Assert.Contains(litRetrieved, item => item.RawText.Contains("đặt vào trang", StringComparison.Ordinal));
        Assert.Contains(litRetrieved, item => item.RawText.Contains("sổ tay.", StringComparison.Ordinal));
    }

    [Fact]
    public void Effective_payload_for_quiz_strips_pipeline_metadata_only()
    {
        var payload = JsonSerializer.SerializeToElement(new
        {
            topic = "Điện năng",
            bridge_text = "Kiểm tra nhanh.",
            questions = new[]
            {
                new
                {
                    question_id = "q-1",
                    question_instance_id = "qi-1",
                    primary_owner_chapter_id = "ch_1",
                    placement_chapter_id = "ch_1",
                    primary_skill_ids = Array.Empty<string>(),
                    placement_skill_ids = Array.Empty<string>(),
                    reuse_type = "PRIMARY",
                    reuse_reason = "",
                    content_hash = "abc",
                    generation_version = "ai-pipeline-v2",
                    provenance = new { origin = "AI_ADDED", verification_status = "UNVERIFIED" },
                    difficulty = "medium",
                    concentration = "Nhận diện E = P × t.",
                    question = "Công thức điện năng là gì?",
                    question_type = "choice",
                    options = new { A = "E = P × t", B = "E = P / t" },
                    correct_answer = "A",
                    explanation = "E = P × t theo định nghĩa."
                }
            }
        });
        var quiz = new LessonBlock("blk_q", "quiz", "ready", "Quiz", payload, [], "Công thức điện năng là gì?", null);
        var serialized = JsonSerializer.Serialize(AcademicAutoValidator.EffectivePayload(quiz));
        Assert.Contains("question", serialized);
        Assert.Contains("options", serialized);
        Assert.Contains("correct_answer", serialized);
        Assert.Contains("explanation", serialized);
        Assert.Contains("bridge_text", serialized);
        Assert.DoesNotContain("question_instance_id", serialized);
        Assert.DoesNotContain("generation_version", serialized);
        Assert.DoesNotContain("provenance", serialized);
        Assert.DoesNotContain("difficulty", serialized);
        Assert.DoesNotContain("concentration", serialized);
    }

    [Fact]
    public void Coverage_candidate_deduplicates_prose_blocks_without_dropping_quiz_or_edited_section_text()
    {
        const string prose = "Với phương trình bậc hai ax² + bx + c = 0 (a ≠ 0), biệt thức Δ = b² - 4ac, đơn vị 12 V và 6 Ω.";
        var sectionPayload = JsonSerializer.SerializeToElement(new
        {
            intro = prose,
            subsections = new[] { new { heading = "Quy tắc", body = "Kiểm tra điều kiện a ≠ 0 và thay nghiệm vào cả hai vế." } },
            key_takeaway = "Luôn giữ nguyên điều kiện a ≠ 0.",
            role = "core",
            focus = "quadratic"
        });
        var sectionBlock = new LessonBlock("blk_s", "section", "ready", "Quy tắc", sectionPayload, [], prose + "\nKiểm tra điều kiện a ≠ 0", null);
        var sectionEff = JsonSerializer.SerializeToElement(AcademicAutoValidator.EffectivePayload(sectionBlock));
        var sectionCandidateJson = JsonSerializer.Serialize(AcademicAutoValidator.BuildCoverageCandidate("p1/blk_s", sectionBlock, sectionBlock.Text, sectionEff));
        using var sectionDoc = JsonDocument.Parse(sectionCandidateJson);
        Assert.False(sectionDoc.RootElement.TryGetProperty("text", out _));
        var sectionIntro = sectionDoc.RootElement.GetProperty("payload").GetProperty("intro").GetString()!;
        Assert.Contains("a ≠ 0", sectionIntro);
        Assert.Contains("12 V", sectionIntro);
        Assert.Contains("6 Ω", sectionIntro);
        Assert.False(sectionDoc.RootElement.GetProperty("payload").TryGetProperty("focus", out _));
        Assert.True(sectionCandidateJson.Length < JsonSerializer.Serialize(new { id = "p1/blk_s", text = sectionBlock.Text, payload = sectionEff }).Length);

        var editedSection = sectionBlock with { EditedText = "Bản sửa tay: x₁ + x₂ = -b/a khi a ≠ 0 và Δ ≥ 0." };
        var editedEff = JsonSerializer.SerializeToElement(AcademicAutoValidator.EffectivePayload(editedSection));
        var editedJson = JsonSerializer.Serialize(AcademicAutoValidator.BuildCoverageCandidate("p1/blk_s", editedSection, editedSection.EditedText!, editedEff));
        using var editedDoc = JsonDocument.Parse(editedJson);
        Assert.Equal(editedSection.EditedText, editedDoc.RootElement.GetProperty("text").GetString());
        Assert.Contains("Δ ≥ 0", editedDoc.RootElement.GetProperty("payload").GetProperty("body").GetString()!);

        var quizPayload = JsonSerializer.SerializeToElement(new
        {
            questions = new[]
            {
                new { question = "12 V / 6 Ω = ?", options = new { A = "2 A", B = "3 A" }, correct_answer = "A", explanation = "I = U/R = 12/6 = 2 A.", difficulty = "easy", question_id = "q-1" }
            }
        });
        var quizBlock = new LessonBlock("blk_q", "quiz", "ready", "Quiz", quizPayload, [], "12 V / 6 Ω = ?", null);
        var quizEff = JsonSerializer.SerializeToElement(AcademicAutoValidator.EffectivePayload(quizBlock));
        var quizJson = JsonSerializer.Serialize(AcademicAutoValidator.BuildCoverageCandidate("p1/blk_q", quizBlock, quizBlock.Text, quizEff));
        Assert.Contains("\"text\":", quizJson);
        Assert.Contains("correct_answer", quizJson);
        Assert.Contains("explanation", quizJson);
        Assert.DoesNotContain("difficulty", quizJson);
        Assert.DoesNotContain("question_id", quizJson);
    }

    [Fact]
    public async Task Coverage_page_failure_diagnostic_is_recorded_once_per_source_cohort()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('e', 64);
        var manifest = SourceCoverageManifest.BuildFromPages(
            ["Bài tập 1: Tính I khi U = 12 V, R = 6 Ω."], hash, sourceId: sourceId.ToString("D"), bookId: "bk_diag");
        var item = Assert.Single(manifest.Items);
        const string claimText = "Áp dụng định luật Ohm I = U/R = 12/6 = 2 A.";
        BlueprintLesson MakeLesson(string page, string blockId)
        {
            var block = Block(blockId, claimText, JsonSerializer.Serialize(new { body = claimText }));
            var baseLesson = Lesson("Bài " + page, "Chương 1", page, claimText, book: "bk_diag", hash: hash, sourceId: sourceId, block) with
            {
                SourceManifest = manifest,
                SourceCoverageManifestHash = manifest.ManifestHash
            };
            var claim = AcademicAutoValidator.Apply(baseLesson, Assert.Single(BlueprintBook.ClaimsForReview(baseLesson)), block,
                new("supported", "SOURCE_DERIVED", "Matched Ohm example.", [new(item.ItemId, 1, item.RawText)]), "fixture");
            return baseLesson with { ClaimEvidence = [claim] };
        }
        var lessons = new[] { MakeLesson("p1", "b1"), MakeLesson("p2", "b2"), MakeLesson("p3", "b3") };
        var provider = new ThrowingHttpProvider();
        const string keyName = "TPAI_UNIT_FIXTURE_DIAG_DEDUP_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var results = await validator.ValidateAsync(lessons, CancellationToken.None, coverageOnly: true);
            var allCovDiags = results.SelectMany(r => r.AutomaticValidationDiagnostics)
                .Where(d => d.StartsWith("coverage page 1:", StringComparison.Ordinal)).ToArray();
            Assert.Single(allCovDiags);
            Assert.Single(results[0].AutomaticValidationDiagnostics, d => d.StartsWith("coverage page 1:", StringComparison.Ordinal));
            Assert.Empty(results[1].AutomaticValidationDiagnostics);
            Assert.Empty(results[2].AutomaticValidationDiagnostics);
            var review = BlueprintReviewPolicy.Build(results, null, "", null, 2027);
            Assert.Single(review.TechnicalFailures);
            Assert.False(review.CanApprove);
            Assert.False(review.CanPublish);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    private sealed class ThrowingHttpProvider : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Handler());
        private sealed class Handler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
                throw new TaskCanceledException("Simulated verifier timeout");
        }
    }

    [Fact]
    public void HasStaleClaimContext_returns_true_only_when_context_or_verifier_changed()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('a', 64);
        var manifest = SourceCoverageManifest.BuildFromPages(
            ["Phương trình bậc hai ax² + bx + c = 0, a ≠ 0. Δ = b² - 4ac."], hash,
            sourceId: sourceId.ToString("D"), bookId: "bk_ctx");
        var item = Assert.Single(manifest.Items);
        const string claimText = "Xét phương trình bậc hai với a ≠ 0 và biệt thức Δ.";
        var block = Block("b1", claimText, JsonSerializer.Serialize(new { body = claimText }));
        var lesson = Lesson("Bài 1", "Chương 1", "p1", claimText, book: "bk_ctx", hash: hash, sourceId: sourceId, block) with
        {
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var partial = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), block,
            new("partial", "SOURCE_DERIVED", "Partial support.", [new(item.ItemId, 1, item.RawText)]), "model-a");
        lesson = lesson with
        {
            ClaimEvidence = [partial],
            AutomaticValidationActions = ["b1: claim verification context old-hash"]
        };

        var validatorSame = new AcademicAutoValidator(new ThrowingHttpProvider(),
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "model-a" });
        Assert.True(validatorSame.HasStaleClaimContext([lesson]));

        var quizBlock = new LessonBlock("q1", "quiz", "ready", "Quiz",
            JsonSerializer.SerializeToElement(new { questions = new[] { new { question = claimText, correct_answer = "A", options = new { A = "1", B = "2" } } } }),
            [], claimText, null);
        var quizLesson = Lesson("Bài 2", "Chương 1", "p1", claimText, book: "bk_ctx", hash: hash, sourceId: sourceId, quizBlock) with
        {
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var quizPartial = AcademicAutoValidator.Apply(quizLesson, Assert.Single(BlueprintBook.ClaimsForReview(quizLesson)), quizBlock,
            new("partial", "SOURCE_DERIVED", "Partial quiz.", [new(item.ItemId, 1, item.RawText)]), "model-a");
        quizLesson = quizLesson with
        {
            ClaimEvidence = [quizPartial],
            AutomaticValidationActions = ["q1: claim verification context stale-pre-quiz-strip"]
        };
        Assert.True(validatorSame.HasStaleClaimContext([quizLesson]));

        var validatorVerified = lesson with
        {
            ClaimEvidence = [AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), block,
                new("supported", "SOURCE_DERIVED", "Verified.", [new(item.ItemId, 1, item.RawText)]), "model-a")]
        };
        Assert.False(validatorSame.HasStaleClaimContext([validatorVerified]));
    }

    [Fact]
    public void Unresolved_placeholder_detector_catches_pipeline_tokens_and_ignores_real_citations_and_examples()
    {
        Assert.Equal("[source-id]", AcademicAutoValidator.FindUnresolvedPlaceholder("Đáp án hợp lệ. [source-id]"));
        Assert.Equal("[TODO]", AcademicAutoValidator.FindUnresolvedPlaceholder("Cần bổ sung dẫn chứng [TODO] ở cuối câu."));
        Assert.Equal("[insert citation]", AcademicAutoValidator.FindUnresolvedPlaceholder("Tham chiếu [insert citation] tại đây."));
        Assert.True(AcademicAutoValidator.IsUnresolvedPipelinePlaceholder("[source-id]"));
        Assert.False(AcademicAutoValidator.IsUnresolvedPipelinePlaceholder("[src-e0498a886ba0ed85]"));
        Assert.Null(AcademicAutoValidator.FindUnresolvedPlaceholder("Nguồn [src-e0498a886ba0ed85], trang [p. 3], tài liệu [1], đoạn [0; 1]."));
        Assert.Null(AcademicAutoValidator.FindUnresolvedPlaceholder("Không dùng mã giữ chỗ `[source-id]` trong câu trả lời."));
        Assert.Null(AcademicAutoValidator.FindUnresolvedPlaceholder("Ví dụ về placeholder [source-id] cần được xóa trước khi xuất bản."));

        var sourceId = Guid.NewGuid();
        var hash = new string('f', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [new SourceExtractedLine(1, "V4: Chấm theo bám chủ đề, diễn đạt mạch lạc, không ép trùng câu chữ.")],
            1, hash, sourceId.ToString("D"), "bk_lit");
        var item = manifest.Items[0];
        var origQuiz = new LessonBlock("q_lit", "quiz", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                questions = new[]
                {
                    new
                    {
                        question_id = "q-1",
                        question = "Viết 3–4 câu về điều bình dị quanh mình.",
                        options = new { },
                        correct_answer = "Bài viết cần bám chủ đề và mạch lạc. [source-id]",
                        explanation = "Đánh giá theo tiêu chí bài viết mở. [source-id]"
                    }
                }
            }), [], "Viết 3–4 câu về điều bình dị quanh mình.", null);
        var lesson = Lesson("Văn", "C1", "1", "Body", "bk_lit", hash, sourceId, origQuiz) with
        {
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), origQuiz,
            new("partial", "SOURCE_DERIVED", "Chứa placeholder chưa giải quyết.", [new(item.ItemId, 1, item.RawText)]), "model-a");
        lesson = lesson with { ClaimEvidence = [claim] };

        Assert.Equal("[source-id]", AcademicAutoValidator.QuizExplanationArtifact(lesson, origQuiz, claim));
        var elig = AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, origQuiz, claim);
        Assert.True(elig.Eligible);
        Assert.Equal("QUIZ_ARTIFACT", elig.Category);
        Assert.Equal("[source-id]", elig.TargetToken);

        var cleanedBoth = origQuiz with
        {
            Payload = JsonSerializer.SerializeToElement(new
            {
                questions = new[]
                {
                    new
                    {
                        question_id = "q-1",
                        question = "Viết 3–4 câu về điều bình dị quanh mình.",
                        options = new { },
                        correct_answer = "Bài viết cần bám chủ đề và mạch lạc.",
                        explanation = "Đánh giá theo tiêu chí bài viết mở."
                    }
                }
            })
        };
        var alteredAnswer = origQuiz with
        {
            Payload = JsonSerializer.SerializeToElement(new
            {
                questions = new[]
                {
                    new
                    {
                        question_id = "q-1",
                        question = "Viết 3–4 câu về điều bình dị quanh mình.",
                        options = new { },
                        correct_answer = "Đáp án khác hẳn.",
                        explanation = "Đánh giá theo tiêu chí bài viết mở."
                    }
                }
            })
        };
        var stillHasPlaceholder = origQuiz with
        {
            Payload = JsonSerializer.SerializeToElement(new
            {
                questions = new[]
                {
                    new
                    {
                        question_id = "q-1",
                        question = "Viết 3–4 câu về điều bình dị quanh mình.",
                        options = new { },
                        correct_answer = "Bài viết cần bám chủ đề và mạch lạc. [source-id]",
                        explanation = "Đánh giá theo tiêu chí bài viết mở."
                    }
                }
            })
        };
        Assert.True(AcademicAutoValidator.PreservesQuizRemovingExplanationArtifact(origQuiz, cleanedBoth, "[source-id]"));
        Assert.False(AcademicAutoValidator.PreservesQuizRemovingExplanationArtifact(origQuiz, alteredAnswer, "[source-id]"));
        Assert.False(AcademicAutoValidator.PreservesQuizRemovingExplanationArtifact(origQuiz, stillHasPlaceholder, "[source-id]"));
        Assert.False(AcademicAutoValidator.PreservesQuizRemovingExplanationArtifact(origQuiz, origQuiz, "[source-id]"));
    }

    [Fact]
    public void Evaluate_repair_eligibility_classifies_real_defects_and_blocks_ambiguous_or_unsupported_claims()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('e', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [
                new SourceExtractedLine(1, "Minh went home at 11:30 a.m. because he had a music lesson."),
                new SourceExtractedLine(2, "Điện năng E = P × t. Nếu P tính bằng watt và t bằng giây thì E có đơn vị joule (J).")
            ],
            2, hash, sourceId.ToString("D"), "bk_mix");
        var engItem = manifest.Items[0];
        var physItem = manifest.Items[1];

        var engCard = Block("fc_1", "Minh went home because no reason.");
        var physCard = Block("fc_2", "E = P × t.");
        var quizDup = new LessonBlock("q_dup", "quiz", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                questions = new[]
                {
                    new
                    {
                        question_id = "q-dup",
                        question = "Bài tập V4: Viết 3–4 câu về điều bình dị.",
                        options = new { },
                        correct_answer = "Chấm theo bám chủ đề, diễn đạt mạch lạc.",
                        explanation = "Chấm theo bám chủ đề, diễn đạt mạch lạc."
                    }
                }
            }), [], "Bài tập V4: Viết 3–4 câu về điều bình dị.", null);
        var mathDefect = Block("sec_math", "Hệ phương trình bài toán vé.");
        var nuanceBlock = Block("sec_eng_nuance", "was với số ít, were với số nhiều.");
        var lesson = Lesson("Mix", "C1", "1", "Body", "bk_mix", hash, sourceId,
            engCard, physCard, quizDup, mathDefect, nuanceBlock) with
        {
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var claims = BlueprintBook.ClaimsForReview(lesson);

        var engClaim = AcademicAutoValidator.Apply(lesson, claims.Single(c => c.BlockId == "fc_1"), engCard,
            new("partial", "SOURCE_DERIVED", "The answer to why Minh went home is incorrect: the source says he had a music lesson.",
                [new(engItem.ItemId, 1, engItem.RawText)]), "model-a");
        var physClaim = AcademicAutoValidator.Apply(lesson, claims.Single(c => c.BlockId == "fc_2"), physCard,
            new("partial", "SOURCE_DERIVED", "Thẻ không nói rõ điều kiện đơn vị của công thức tổng quát.",
                [new(physItem.ItemId, 2, physItem.RawText)]), "model-a");
        var dupClaim = AcademicAutoValidator.Apply(lesson, claims.Single(c => c.BlockId == "q_dup"), quizDup,
            new("partial", "SOURCE_DERIVED", "Đáp án và giải thích lặp lại nguyên văn nhau và bỏ sót yêu cầu viết 3–4 câu.",
                [new(engItem.ItemId, 1, engItem.RawText)]), "model-a");
        var mathClaim = AcademicAutoValidator.Apply(lesson, claims.Single(c => c.BlockId == "sec_math"), mathDefect,
            new("partial", "SOURCE_DERIVED", "Phần bài toán vé không lập thành hệ hai phương trình: phương trình đầu chứa lời giải thích bằng chữ.",
                [new(physItem.ItemId, 2, physItem.RawText)]), "model-a");
        var nuanceClaim = AcademicAutoValidator.Apply(lesson, claims.Single(c => c.BlockId == "sec_eng_nuance"), nuanceBlock,
            new("partial", "SOURCE_DERIVED", "Quy tắc thiếu ngoại lệ như “you”; phần còn lại hợp lệ.",
                [new(engItem.ItemId, 1, engItem.RawText)]), "model-a");
        var verifiedClaim = AcademicAutoValidator.Apply(lesson, claims.Single(c => c.BlockId == "sec_eng_nuance"), nuanceBlock,
            new("supported", "SOURCE_DERIVED", "Hợp lệ hoàn toàn.", [new(engItem.ItemId, 1, engItem.RawText)]), "model-a");

        Assert.Equal("CONFIRMED_CONTENT_DEFECT", AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, engCard, engClaim).Category);
        Assert.Equal("CONFIRMED_CONTENT_DEFECT", AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, physCard, physClaim).Category);
        Assert.Equal("QUIZ_INCOMPLETE_DUPLICATE", AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, quizDup, dupClaim).Category);
        Assert.Equal("CONFIRMED_CONTENT_DEFECT", AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, mathDefect, mathClaim).Category);
        Assert.False(AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, nuanceBlock, nuanceClaim).Eligible);
        Assert.False(AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, nuanceBlock, verifiedClaim).Eligible);
        // Unbound/stale source hash must never authorize automatic repair.
        var unboundClaim = engClaim with { MachineSourceHash = new string('0', 64) };
        Assert.False(AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, engCard, unboundClaim).Eligible);
    }

    [Fact]
    public void Validate_mermaid_diagram_detects_academic_logic_conditions_and_malformed_syntax()
    {
        var badNoRealRoot = """
            flowchart TD
                delta["Tính Δ = b² - 4ac"] --> sign{"Xét dấu Δ"}
                sign -- "Δ < 0" --> none["Không có nghiệm thực"]
                none --> check["Thế nghiệm tìm được vào phương trình để kiểm tra"]
                check --> finish([Kết thúc])
            """;
        var badNoRealRootResult = AcademicAutoValidator.ValidateMermaidDiagram(badNoRealRoot);
        Assert.False(badNoRealRootResult.IsValid);
        Assert.Contains("NO_REAL_ROOT_CHECK_EDGE", badNoRealRootResult.Defects);

        var goodQuadratic = """
            flowchart TD
                delta["Tính Δ = b² - 4ac"] --> sign{"Xét dấu Δ"}
                sign -- "Δ < 0" --> none["Không có nghiệm thực"]
                sign -- "Δ = 0" --> one["Một nghiệm kép"]
                none --> finish([Kết thúc])
                one --> check["Thế nghiệm tìm được vào phương trình để kiểm tra"]
                check --> finish
            """;
        Assert.True(AcademicAutoValidator.ValidateMermaidDiagram(goodQuadratic).IsValid);

        var badViete = """
            flowchart TD
                equation["Phương trình<br/>ax² + bx + c = 0, a ≠ 0"] --> roots["Hai nghiệm<br/>x₁ và x₂"]
                roots --> sum["Tổng hai nghiệm<br/>x₁ + x₂ = −b/a"]
            """;
        Assert.Contains("QUADRATIC_VIETE_MISSING_REAL_ROOT_CONDITION", AcademicAutoValidator.ValidateMermaidDiagram(badViete).Defects);

        var goodViete = """
            flowchart TD
                equation["Phương trình ax² + bx + c = 0, a ≠ 0"] --> cond{"Δ ≥ 0?"}
                cond -- "Có" --> roots["Hai nghiệm thực x₁ và x₂"]
                roots --> sum["Tổng: x₁ + x₂ = −b/a"]
            """;
        Assert.True(AcademicAutoValidator.ValidateMermaidDiagram(goodViete).IsValid);

        var badPower = """
            flowchart TD
                start["Xác định đại lượng"] --> ir["P = I²R"]
                ir --> ur["P = U²/R"]
            """;
        Assert.Contains("DERIVED_POWER_FORMULA_MISSING_OHMIC_CONDITION", AcademicAutoValidator.ValidateMermaidDiagram(badPower).Defects);

        var goodPower = """
            flowchart TD
                start["Điện trở ohmic"] --> ir["P = I²R"]
                ir --> ur["P = U²/R"]
            """;
        Assert.True(AcademicAutoValidator.ValidateMermaidDiagram(goodPower).IsValid);

        Assert.Contains("UNBALANCED_BRACKET", AcademicAutoValidator.ValidateMermaidDiagram("flowchart TD\nA[Open --> B[Done]").Defects);
        Assert.Contains("MISSING_DIAGRAM_HEADER", AcademicAutoValidator.ValidateMermaidDiagram("A --> B").Defects);
        Assert.Contains("UNSAFE_SCRIPT_CONTENT", AcademicAutoValidator.ValidateMermaidDiagram("flowchart TD\nA[\"<script>alert(1)</script>\"] --> B[Done]").Defects);
    }

    [Fact]
    public async Task Dispatch_budget_splits_deeptutor_propose_commit_from_ninerouter_verifier()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "tpai-budget-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var batchId = Guid.NewGuid();
            var budget = new AcademicProviderDispatchBudget(
                new AcademicProviderDispatchBudgetOptions
                {
                    BatchId = batchId,
                    MaximumDispatches = 1,
                    Operation = "verifier",
                    MaxDeepTutorRequests = 2,
                    MaxDeepTutorCandidates = 1
                },
                new AcademicStagingOptions { RootPath = tempDir });

            // DeepTutor propose + commit consume only the DeepTutor budget.
            await budget.ReserveDeepTutorAsync("propose", isCandidate: true, CancellationToken.None);
            await Assert.ThrowsAsync<AcademicProviderDispatchBudgetExceededException>(
                () => budget.ReserveDeepTutorAsync("propose", isCandidate: true, CancellationToken.None));
            await budget.ReserveDeepTutorAsync("commit", isCandidate: false, CancellationToken.None);
            await Assert.ThrowsAsync<AcademicProviderDispatchBudgetExceededException>(
                () => budget.ReserveDeepTutorAsync("commit", isCandidate: false, CancellationToken.None));

            // Verifier budget remains completely intact (1 slot), then stops at 2nd.
            await budget.ReserveAsync(CancellationToken.None);
            await Assert.ThrowsAsync<AcademicProviderDispatchBudgetExceededException>(
                () => budget.ReserveAsync(CancellationToken.None));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    private sealed class FakeMermaidRecoveryPort(string candidateCode, int initialRevision = 1)
        : IAcademicContentGenerationPort, IAcademicSafeContentRecoveryPort
    {
        public int ProposeCalls;
        public int CommitCalls;
        public Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct) =>
            Task.FromResult(new DeepTutorHealth("ok", true, 200, "ok", true));
        public Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false) => throw new NotSupportedException();
        public Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { book = new { revision = initialRevision } }));
        public Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<AcademicBlockRecoveryResult> ProposeBlockRegenerationCandidateAsync(
            string bookId, string pageId, string blockId, string reason, int revision, Guid operationId, CancellationToken ct)
        {
            ProposeCalls++;
            var candidate = JsonSerializer.SerializeToElement(new
            {
                id = blockId,
                type = "figure",
                status = "ready",
                title = "",
                payload = new
                {
                    render_type = "mermaid",
                    description = "Sơ đồ quy trình giải phương trình bậc hai.",
                    bridge_text = "Sơ đồ khái quát các bước.",
                    code = new { language = "mermaid", content = candidateCode }
                }
            });
            return Task.FromResult(new AcademicBlockRecoveryResult(
                operationId, "PROPOSED", revision, new string('a', 64), new string('b', 64), candidate));
        }
        public Task<AcademicBlockRecoveryResult> CommitBlockRegenerationCandidateAsync(
            string bookId, Guid operationId, int expectedRevision, string originalBlockHash, string candidateHash, CancellationToken ct)
        {
            CommitCalls++;
            var committed = JsonSerializer.SerializeToElement(new
            {
                id = "fig_1",
                type = "figure",
                status = "ready",
                title = "",
                payload = new
                {
                    render_type = "mermaid",
                    description = "Sơ đồ quy trình giải phương trình bậc hai.",
                    bridge_text = "Sơ đồ khái quát các bước.",
                    code = new { language = "mermaid", content = candidateCode }
                }
            });
            return Task.FromResult(new AcademicBlockRecoveryResult(
                operationId, "COMMITTED", expectedRevision + 1, originalBlockHash, candidateHash, committed));
        }
    }

    [Fact]
    public async Task Repair_only_rejects_defective_mermaid_and_commits_valid_mermaid_without_verifier_calls()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('c', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [new SourceExtractedLine(1, "Khi Δ < 0 phương trình vô nghiệm thực.")], 1, hash, sourceId.ToString("D"), "bk_m");
        var badMermaid = """
            flowchart TD
                sign{"Xét dấu Δ"} -- "Δ < 0" --> none["Không có nghiệm thực"]
                none --> check["Thế nghiệm tìm được vào phương trình để kiểm tra"]
                check --> finish([Kết thúc])
            """;
        var fixedMermaid = """
            flowchart TD
                sign{"Xét dấu Δ"} -- "Δ < 0" --> none["Không có nghiệm thực"]
                none --> finish([Kết thúc])
                sign -- "Δ = 0" --> one["Nghiệm kép"]
                one --> check["Thế nghiệm tìm được vào phương trình để kiểm tra"]
                check --> finish
            """;
        var fig = new LessonBlock("fig_1", "figure", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                render_type = "mermaid",
                description = "Sơ đồ quy trình giải phương trình bậc hai.",
                bridge_text = "Sơ đồ khái quát các bước.",
                code = new { language = "mermaid", content = badMermaid }
            }), [], "", null);
        var lesson = Lesson("Toán", "C1", "p1", "Body", "bk_m", hash, sourceId, fig) with
        {
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };

        var validator = new AcademicAutoValidator(new ThrowingHttpProvider(),
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "model-a" });
        Assert.True(validator.HasEligibleRepair([lesson], ["fig_1"]));
        Assert.False(validator.HasEligibleRepair([lesson], ["other_block"]));

        // Defective candidate must be rejected, never committed, preserving original content.
        var badPort = new FakeMermaidRecoveryPort(badMermaid.Replace("Nghiệm", "Nghiệm "));
        var rejected = await validator.ValidateAsync([lesson], CancellationToken.None, badPort,
            verifyCoverage: false, repairOnly: true, repairBlockIds: ["fig_1"]);
        Assert.Equal(1, badPort.ProposeCalls);
        Assert.Equal(0, badPort.CommitCalls);
        Assert.Contains("preservation_rejected", string.Join(" ", rejected[0].AutomaticValidationDiagnostics));
        Assert.Equal(badMermaid, rejected[0].Blocks[0].Payload.GetProperty("code").GetProperty("content").GetString());

        // Valid candidate commits safely via revision-checked port without touching unrelated claims/coverage.
        var goodPort = new FakeMermaidRecoveryPort(fixedMermaid);
        var accepted = await validator.ValidateAsync([lesson], CancellationToken.None, goodPort,
            verifyCoverage: false, repairOnly: true, repairBlockIds: ["fig_1"]);
        Assert.Equal(1, goodPort.ProposeCalls);
        Assert.Equal(1, goodPort.CommitCalls);
        Assert.Equal(fixedMermaid, accepted[0].Blocks[0].Payload.GetProperty("code").GetProperty("content").GetString());

        // Normal automatic validation path (repairOnly: false) discovers and invokes the same
        // guarded repair workflow without requiring manual repairBlockIds when the verifier is healthy.
        var autoValidator = new AcademicAutoValidator(new StaticSupportedProvider(),
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "model-a", UseResponsesApi = false });
        var autoPort = new FakeMermaidRecoveryPort(fixedMermaid);
        var autoAccepted = await autoValidator.ValidateAsync([lesson], CancellationToken.None, autoPort,
            verifyCoverage: true, repairOnly: false, repairBlockIds: null);
        Assert.True(autoPort.ProposeCalls == 1, $"ProposeCalls={autoPort.ProposeCalls}; diags={string.Join(" | ", autoAccepted[0].AutomaticValidationDiagnostics)}");
        Assert.Equal(1, autoPort.CommitCalls);
        Assert.Equal(fixedMermaid, autoAccepted[0].Blocks[0].Payload.GetProperty("code").GetProperty("content").GetString());
    }

    private sealed class StaticSupportedProvider : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Handler());
        private sealed class Handler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
                Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"choices":[{"message":{"content":"{\"outcome\":\"supported\",\"origin\":\"SOURCE_EXACT\",\"rationale\":\"ok\",\"evidence\":[]}"}}]}""",
                        System.Text.Encoding.UTF8, "application/json")
                });
        }
    }

    [Fact]
    public void Answer_key_retrieves_short_labelled_subanswer_as_partial_candidate_not_verified_coverage()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('a', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [
                new SourceExtractedLine(1, "Answer key"),
                new SourceExtractedLine(1, "E1: Six. E2: 8:00 a.m. E3: Because he had a music lesson. E4: watered. E5: Six tomato seedlings were planted by them.")
            ],
            1, hash, sourceId.ToString("D"), "bk_eng");
        var e4Block = Block("blk_e4", "Question E4: Yesterday, Hoa watered the plants.");
        var unrelated = Block("blk_u", "Students should water plants regularly every morning.");
        var lesson = Lesson("Eng", "C1", "pg_e4", "Body", "bk_eng", hash, sourceId, e4Block, unrelated) with
        {
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };

        var pairs = SourceCoverageManifest.AnswerEntryPairs(manifest.Items.Single(i => i.ContentType == "ANSWER").RawText);
        Assert.Contains(("E4", "watered"), pairs);

        var evaluated = manifest.Evaluate([lesson]);
        var ans = evaluated.Items.Single(i => i.ContentType == "ANSWER");
        Assert.Equal(SourceCoverageManifest.Partial, ans.State);
        Assert.Null(ans.MachineVerification);
        Assert.Contains("pg_e4/blk_e4", ans.CoveredByBlockIds);
        Assert.DoesNotContain("pg_e4/blk_u", ans.CoveredByBlockIds);
    }

    [Fact]
    public void Malformed_system_repair_directive_requires_in_place_replacement()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('b', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [new SourceExtractedLine(6, "Bài C: 2x+3y=210, 3x+2y=240. x = 60, y = 30.")],
            6, hash, sourceId.ToString("D"), "bk_math");
        var item = manifest.Items[0];
        var sec = Block("sec_ticket", "Hệ phương trình bài toán vé bị viết bằng lời.");
        var lesson = Lesson("Toán", "C1", "pg_rev", "Body", "bk_math", hash, sourceId, sec) with
        {
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), sec,
            new("partial", "SOURCE_DERIVED",
                "Phần bài toán vé không lập thành hệ hai phương trình: phương trình đầu chứa lời giải thích bằng chữ.",
                [new(item.ItemId, 6, item.RawText)]), "model-a");

        var elig = AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, sec, claim);
        Assert.True(elig.Eligible);
        Assert.Equal("CONFIRMED_CONTENT_DEFECT", elig.Category);
        Assert.Contains("DIRECTLY IN PLACE", elig.Reason);
        Assert.Contains("do NOT append a duplicate example", elig.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Physics_manifest_protects_units_and_marks_changed_answer_transformed()
    {
        var fixture = Manifest().PhysicsOhm;
        var lines = fixture.SourceLines.Select(text => new SourceExtractedLine(fixture.PdfPage, text)).ToArray();
        var manifest = SourceCoverageManifest.BuildFromLines(lines, 2, new string('d', 64),
            Guid.NewGuid().ToString("D"), "bk_khtn");
        var lesson = ManifestLesson(fixture.CoveredBlocks, fixture.Subject, fixture.PdfPage);

        var covered = manifest.Evaluate([lesson]);
        Assert.All(covered.Items, item => Assert.Equal(SourceCoverageManifest.Partial, item.State));

        var changed = fixture.CoveredBlocks.Select(block => block.Replace("8 V", "9 V")).ToArray();
        var transformed = manifest.Evaluate([ManifestLesson(changed, fixture.Subject, fixture.PdfPage)]);
        var missing = transformed.Items.Where(item => item.State == SourceCoverageManifest.Transformed).ToArray();
        Assert.NotEmpty(missing);
        Assert.Contains(missing.SelectMany(item => item.MissingProtectedTokens),
            token => token.Contains("8", StringComparison.Ordinal) && (token.StartsWith("EQ:") || token.StartsWith("UNIT:")));
    }

    [Fact]
    public void Skill_graph_returns_cycle_path_and_topological_order_for_unit_conversion_vs_problem_solving()
    {
        var unitConversion = Guid.NewGuid();
        var problemSolving = Guid.NewGuid();
        var edges = new[] { (problemSolving, unitConversion) }; // problem solving currently depends on unit conversion

        var cycle = SkillGraph.FindCyclePath(unitConversion, problemSolving, edges);
        Assert.NotEmpty(cycle);
        Assert.Contains(unitConversion, cycle);
        Assert.Contains(problemSolving, cycle);
        var text = SkillGraph.DescribePath(cycle, id => id == unitConversion ? "Chuyển đổi đơn vị" : "Giải bài toán");
        Assert.Contains("Chuyển đổi đơn vị", text);
        Assert.Contains("→", text);

        var order = SkillGraph.TopologicalOrder([problemSolving, unitConversion], edges);
        Assert.NotNull(order);
        Assert.True(Array.IndexOf(order!, unitConversion) < Array.IndexOf(order!, problemSolving));

        var cyclePathForSelf = SkillGraph.FindCyclePath(unitConversion, unitConversion, edges);
        Assert.Equal([unitConversion, unitConversion], cyclePathForSelf);
    }

    [Fact]
    public void Relation_semantics_keep_related_bidirectional_and_never_force_unknown_into_prerequisite()
    {
        var first = Lesson("Bài 1", "Chương 1", "1", "Nội dung " + new string('a', 200));
        var second = Lesson("Bài 2", "Chương 1", "2", "Nội dung " + new string('b', 200));
        first = first with
        {
            SkillProposals = [new("Chuyển đổi đơn vị", ["Đổi đơn vị đo"])],
            SkillPrerequisiteProposals =
            [
                new("Chuyển đổi đơn vị", second.Id, "Giải bài toán", "Hai kỹ năng hỗ trợ nhau khi giải bài tập.")
                {
                    RelationType = "RELATED", Status = "APPROVED", ReviewedBy = Manager, ReviewedAt = ReviewedAt,
                    Note = "Liên hệ hai chiều, không phải tiên quyết."
                },
                new("Chuyển đổi đơn vị", second.Id, "Giải bài toán", "Chưa đủ căn cứ xác định quan hệ.")
                {
                    RelationType = "UNKNOWN", Status = "PROPOSED"
                }
            ]
        };
        second = second with
        {
            SkillProposals = [new("Giải bài toán", ["Giải bài tập nhiều bước"])],
            SkillPrerequisiteProposals =
            [
                new("Giải bài toán", first.Id, "Chuyển đổi đơn vị", "Hai kỹ năng hỗ trợ nhau khi giải bài tập.")
                {
                    RelationType = "RELATED", Status = "APPROVED", ReviewedBy = Manager, ReviewedAt = ReviewedAt,
                    Note = "Liên hệ hai chiều, không phải tiên quyết."
                }
            ]
        };
        var rows = new[] { first, second };
        BlueprintBook.Validate(rows);

        var skillIds = new Dictionary<Guid, Guid[]>
        {
            [first.Id] = [Guid.NewGuid()],
            [second.Id] = [Guid.NewGuid()]
        };
        var edges = BlueprintSkillPrerequisiteResolver.ResolveApprovedEdges(rows, skillIds, []);
        Assert.Empty(edges);

        Assert.Equal("PREREQUISITE", BlueprintSkillPrerequisiteResolver.NormalizeRelationType("depends_on"));
        Assert.Equal("RELATED", BlueprintSkillPrerequisiteResolver.NormalizeRelationType("extends"));
        Assert.Equal("RELATED", BlueprintSkillPrerequisiteResolver.NormalizeRelationType("related"));
        Assert.Equal("UNKNOWN", BlueprintSkillPrerequisiteResolver.NormalizeRelationType("mơ hồ"));
    }

    [Fact]
    public void Duplicate_detector_flags_solved_example_keeps_valid_different_data_and_recap_exemption()
    {
        var fixture = Duplication().PhysicsCircuit;
        var blocks = fixture.Blocks;
        var rows = new[]
        {
            Lesson("Trang 1", "Chương 1", "1", new string('x', 160), fixture.Book, fixture.Hash, fixture.SourceId,
                Block("b1", blocks["original"])),
            Lesson("Trang 2", "Chương 1", "2", new string('x', 160), fixture.Book, fixture.Hash, fixture.SourceId,
                Block("b2", blocks["duplicate"])),
            Lesson("Trang 3", "Chương 1", "3", new string('x', 160), fixture.Book, fixture.Hash, fixture.SourceId,
                Block("b3", blocks["validDifferent"])),
            Lesson("Trang 4", "Chương 1", "4", new string('x', 160), fixture.Book, fixture.Hash, fixture.SourceId,
                Block("b4", blocks["recap"].Replace("Ôn tập nhanh:", "Ôn tập:"), "{\"purpose\":\"recap\"}"))
        };

        var candidates = DeterministicDuplicateDetector.Analyze(rows);

        var duplicate = Assert.Single(candidates, candidate => candidate.Scope == "BLOCK" &&
            candidate.Kind == "SOLVED_EXAMPLE" &&
            new[] { candidate.LeftKey, candidate.RightKey }.OrderBy(key => key).SequenceEqual(["1/b1", "2/b2"]));
        Assert.False(duplicate.Exempt);
        Assert.Equal("NEEDS_REVIEW", duplicate.Status);

        Assert.DoesNotContain(candidates, candidate =>
            candidate.LeftKey.StartsWith("3/", StringComparison.Ordinal) ||
            candidate.RightKey.StartsWith("3/", StringComparison.Ordinal));

        Assert.Contains(candidates, candidate =>
            (candidate.LeftKey == "1/b1" && candidate.RightKey == "4/b4" ||
             candidate.LeftKey == "4/b4" && candidate.RightKey == "1/b1") &&
            candidate.Exempt && candidate.Status == "EXEMPT_PRESERVED");

        var annotated = DeterministicDuplicateDetector.Annotate(rows);
        Assert.Equal(rows.Length, annotated.Length);
        Assert.Equal(blocks["original"], annotated[0].Blocks[0].Text);
        Assert.Equal(blocks["duplicate"], annotated[1].Blocks[0].Text);
        Assert.Empty(annotated[2].DuplicateCandidates);
        Assert.NotEmpty(annotated[0].DuplicateCandidates);
        Assert.NotEmpty(annotated[1].DuplicateCandidates);
    }

    [Fact]
    public void Duplicate_detector_covers_page_chapter_and_book_scopes_without_deleting()
    {
        var text = "Định luật Ôm cho đoạn mạch: cường độ dòng điện tỉ lệ thuận với hiệu điện thế và tỉ lệ nghịch với điện trở của đoạn mạch. " + new string('n', 80);
        var rows = new[]
        {
            Lesson("Bài A", "Chương A", "1", text, "book-A", "hash-A", Guid.NewGuid(), Block("b1", text)),
            Lesson("Bài A", "Chương A", "2", text, "book-A", "hash-A", Guid.NewGuid(), Block("b2", text)),
            Lesson("Bài B", "Chương B", "1", text, "book-B", "hash-B", Guid.NewGuid(), Block("b3", text))
        };

        var candidates = DeterministicDuplicateDetector.Analyze(rows);

        Assert.Contains(candidates, candidate => candidate.Scope == "BLOCK" && !candidate.Exempt);
        Assert.Contains(candidates, candidate => candidate.Scope == "PAGE" && !candidate.Exempt);
        Assert.Contains(candidates, candidate => candidate.Scope == "CHAPTER" && !candidate.Exempt);
        Assert.Contains(candidates, candidate => candidate.Scope == "BOOK" && !candidate.Exempt);
        Assert.Equal(rows.Length, DeterministicDuplicateDetector.Annotate(rows).Length);
    }

    [Fact]
    public void Provenance_origin_is_separated_from_verification_and_fails_closed_at_publication()
    {
        var fixture = Provenance();
        var sourceId = fixture.SourceId;
        var exactBlock = Block("b-exact", fixture.Snippet);
        var derivedBlock = Block("b-derived", fixture.DerivedText);
        var paraphrasedBlock = new LessonBlock("b-paraphrased", "text", "ready", "", Json("{}"), [], fixture.Excerpt,
            null, fixture.ParaphrasedText);
        var aiBlock = Block("b-ai", fixture.AiEnrichmentText);
        var unverifiedBlock = Block("b-unverified", fixture.UnverifiedText);
        var lesson = Lesson("Bài định luật Ôm", "Chương 1", "1",
            string.Join("\n", fixture.Snippet, fixture.DerivedText, fixture.ParaphrasedText,
                fixture.AiEnrichmentText, fixture.UnverifiedText),
            "book-1", fixture.SourceHash, sourceId,
            exactBlock, derivedBlock, paraphrasedBlock, aiBlock, unverifiedBlock) with
        {
            Matches =
            [
                new("b-exact", 3, fixture.Snippet),
                new("b-derived", 3, "U = I.R = 8 V"),
                new("b-paraphrased", 3, fixture.Excerpt)
            ],
            DeepTutorProvenance = new DeepTutorPageProvenance("1.2", new string('a', 64), new string('b', 64))
            {
                ProviderName = "DeepTutor", ProviderVersion = "1.7.7"
            }
        };

        var claims = BlueprintBook.ClaimsForReview(lesson);
        var exact = claims.Single(claim => claim.BlockId == "b-exact");
        var derived = claims.Single(claim => claim.BlockId == "b-derived");
        var paraphrased = claims.Single(claim => claim.BlockId == "b-paraphrased");
        var ai = claims.Single(claim => claim.BlockId == "b-ai");
        var unverified = claims.Single(claim => claim.BlockId == "b-unverified");

        Assert.Equal("SOURCE_EXACT", exact.Origin);
        Assert.Equal("UNREVIEWED", exact.VerificationStatus);
        Assert.Equal("DeepTutor", exact.ProviderName);
        Assert.Equal("1.7.7", exact.ProviderVersion);
        Assert.Equal(1.0, exact.Confidence);
        Assert.Contains(exact.EvidencePointers, pointer => pointer.Kind == "PDF_PAGE" && pointer.PdfPage == 3);
        Assert.Equal("UNVERIFIED", derived.Origin);
        Assert.Equal("UNVERIFIED", paraphrased.Origin);
        Assert.Equal("AI_ENRICHMENT", ai.Origin);
        Assert.Equal("UNVERIFIED", unverified.Origin);
        Assert.Null(unverified.Confidence);

        var report = LessonQuality.Review(lesson);
        Assert.Equal("BLOCKED", report.State);
        Assert.Contains(report.Issues, issue => issue.Code == "CLAIM_PROVENANCE" && issue.Severity == "BLOCKER");
        Assert.Contains(report.Issues, issue => issue.Code == "CLAIM_VERIFICATION" && issue.Severity == "BLOCKER");
        var exactReview = report.Claims.Single(claim => claim.BlockId == "b-exact");
        Assert.Equal("SOURCE_EXACT", exactReview.ProvenanceOrigin);
        Assert.Equal("UNREVIEWED", exactReview.VerificationStatus);
        Assert.NotEmpty(exactReview.EvidencePointers);

        var reviewedBase = new BlueprintClaimEvidence("b-ai", fixture.AiEnrichmentText, "NOT_RUN", "SUPPORTED",
            sourceId, "Tài liệu ôn tập", "trang 3", fixture.Snippet, Manager, ReviewedAt, "Giáo viên đã kiểm tra ví dụ mở rộng.")
        {
            Origin = "AI_ENRICHMENT", VerificationStatus = "VERIFIED",
            EvidencePointers = [new ClaimEvidencePointer("PDF_PAGE", "pdf-page:3", 3, "b-ai")],
            ReviewHistory = [new ClaimReviewHistory(ReviewedAt, Manager, "SUPPORTED", "Đã kiểm tra.", "AI_ENRICHMENT", "VERIFIED")]
        };
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateClaimForPublication(reviewedBase));
        reviewedBase = reviewedBase.WithException();
        BlueprintPublicationPolicy.ValidateClaimForPublication(reviewedBase);

        var unverifiedOrigin = reviewedBase with { Origin = "UNVERIFIED", VerificationStatus = "UNREVIEWED" };
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintPublicationPolicy.ValidateClaimForPublication(unverifiedOrigin));

        var notVerified = reviewedBase with { VerificationStatus = "UNREVIEWED" };
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintPublicationPolicy.ValidateClaimForPublication(notVerified));

        var missingHistory = reviewedBase with { ReviewHistory = [] };
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintPublicationPolicy.ValidateClaimForPublication(missingHistory));
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task Skill_prerequisite_writer_serializes_concurrent_opposite_edges_and_returns_cycle_path()
    {
        Assert.Equal("1", Environment.GetEnvironmentVariable("TPAI_RUN_SQLSERVER_CRUD"));
        var baseCs = Environment.GetEnvironmentVariable("TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING");
        Assert.False(string.IsNullOrWhiteSpace(baseCs));
        var builder = new SqlConnectionStringBuilder(baseCs);
        Assert.Matches("(?i)(test|scratch|disposable)", builder.InitialCatalog);
        Assert.StartsWith("(localdb)", builder.DataSource, StringComparison.OrdinalIgnoreCase);
        var database = "TPAI_Test_Prereq_" + Guid.NewGuid().ToString("N")[..8];
        var master = new SqlConnectionStringBuilder(builder.ConnectionString) { InitialCatalog = "master" }.ConnectionString;
        await using var admin = new SqlConnection(master);
        await admin.OpenAsync();
        await using (var create = admin.CreateCommand())
        {
            create.CommandText = $"CREATE DATABASE [{database}]";
            await create.ExecuteNonQueryAsync();
        }
        var connectionString = new SqlConnectionStringBuilder(builder.ConnectionString) { InitialCatalog = database }.ConnectionString;
        var options = new DbContextOptionsBuilder<LearningDbContext>().UseSqlServer(connectionString).Options;
        try
        {
            await using (var setup = new LearningDbContext(options))
            {
                await setup.Database.ExecuteSqlRawAsync("""
                    CREATE TABLE dbo.skills (
                        id uniqueidentifier NOT NULL PRIMARY KEY,
                        code varchar(64) NOT NULL,
                        name nvarchar(200) NOT NULL,
                        topic_id uniqueidentifier NOT NULL,
                        learning_objective nvarchar(1000) NULL,
                        grade_level tinyint NOT NULL DEFAULT 9,
                        description nvarchar(max) NULL,
                        difficulty_tier tinyint NOT NULL DEFAULT 1,
                        is_active bit NOT NULL DEFAULT 1,
                        created_at datetime2(3) NOT NULL DEFAULT sysutcdatetime()
                    );
                    CREATE TABLE dbo.skill_prerequisites (
                        id uniqueidentifier NOT NULL PRIMARY KEY,
                        skill_id uniqueidentifier NOT NULL,
                        prerequisite_skill_id uniqueidentifier NOT NULL,
                        min_mastery_threshold decimal(5,2) NOT NULL DEFAULT 70,
                        created_at datetime2(3) NOT NULL DEFAULT sysutcdatetime()
                    );
                    """);
                var topic = Guid.NewGuid();
                setup.Skills.AddRange(
                    new Skill { Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), Code = "UNIT_CONVERSION", Name = "Chuyển đổi đơn vị", TopicId = topic, GradeLevel = 9, DifficultyTier = 1, IsActive = true, CreatedAt = DateTime.UtcNow },
                    new Skill { Id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"), Code = "PROBLEM_SOLVING", Name = "Giải bài toán", TopicId = topic, GradeLevel = 9, DifficultyTier = 2, IsActive = true, CreatedAt = DateTime.UtcNow });
                await setup.SaveChangesAsync();
            }

            var unitConversion = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            var problemSolving = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
            await using var db1 = new LearningDbContext(options);
            await using var db2 = new LearningDbContext(options);
            var results = await Task.WhenAll(
                SkillPrerequisiteWriter.AddAsync(db1, unitConversion, problemSolving, 70, CancellationToken.None),
                SkillPrerequisiteWriter.AddAsync(db2, problemSolving, unitConversion, 70, CancellationToken.None));

            Assert.Equal(1, results.Count(result => result.Success));
            var failed = results.Single(result => !result.Success);
            Assert.Equal("PREREQUISITE_CYCLE", failed.Code);
            Assert.Equal(422, failed.StatusCode);
            Assert.NotNull(failed.CyclePath);
            Assert.True(failed.CyclePath!.Length >= 3);
            Assert.Contains(failed.CyclePath!, step => step.SkillId == unitConversion);
            Assert.Contains(failed.CyclePath!, step => step.SkillId == problemSolving);
            Assert.Contains("→", failed.Message);

            await using var verify = new LearningDbContext(options);
            var stored = await verify.SkillPrerequisites.AsNoTracking().ToListAsync();
            Assert.Single(stored);
            var duplicate = await SkillPrerequisiteWriter.AddAsync(verify, stored[0].SkillId,
                stored[0].PrerequisiteSkillId, 70, CancellationToken.None);
            Assert.False(duplicate.Success);
            Assert.Equal("PREREQUISITE_EXISTS", duplicate.Code);
            Assert.Equal(409, duplicate.StatusCode);

            var storedEdge = stored[0];
            var opposite = storedEdge.SkillId == unitConversion
                ? (SkillId: problemSolving, PrerequisiteId: unitConversion)
                : (SkillId: unitConversion, PrerequisiteId: problemSolving);
            var cyclic = await SkillPrerequisiteWriter.AddAsync(verify, opposite.SkillId, opposite.PrerequisiteId, 70,
                CancellationToken.None);
            Assert.False(cyclic.Success);
            Assert.Equal("PREREQUISITE_CYCLE", cyclic.Code);
            Assert.Equal(422, cyclic.StatusCode);
            Assert.NotNull(cyclic.CyclePath);
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var cleanup = new SqlConnection(master);
            await cleanup.OpenAsync();
            await using var drop = cleanup.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}];";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static BlueprintLesson ManifestLesson(string[] blocks, string subject = "Toán", int page = 1) =>
        new(Guid.NewGuid(), subject, "Chủ đề", "Kỹ năng", "Mục tiêu", [], "Chương 1", "Bài 1",
            string.Join("\n", blocks), false, Guid.NewGuid(), "source.pdf", new string('f', 64), "bk_1",
            page.ToString(), "SGK trang 1")
        {
            SchemaVersion = 1,
            Blocks = blocks.Select((text, index) => Block($"b{index + 1}", text)).ToArray()
        };

    [Fact]
    public void Prior_candidate_rejection_blocks_automatic_retry_unless_explicitly_targeted_via_repair_only()
    {
        var sourceId = Guid.NewGuid();
        var srcHash = new string('a', 64);
        var quizBlock = new LessonBlock("blk_q", "quiz", "ready", "", JsonSerializer.SerializeToElement(new
        {
            questions = new[]
            {
                new { question_id = "q-1", question = "Viết 3 câu.", correct_answer = "Đáp án. [source-id]", explanation = "Giải thích. [source-id]" }
            }
        }), [], "", null, null, null);
        var claim = new BlueprintClaimEvidence("blk_q", "Viết 3 câu. Đáp án. [source-id]", "INCONCLUSIVE", "UNREVIEWED",
            sourceId, "source.pdf", "p1", "V4: mở.", null, null, null)
        {
            MachineOutcome = "partial",
            MachineRationale = "Chứa [source-id] chưa giải quyết.",
            MachineSourceHash = srcHash,
            MachinePayloadHash = AcademicAutoValidator.PayloadHash(quizBlock),
            EvidencePointers = [new ClaimEvidencePointer("SRC", "src-1", 1, "blk_q", SourceDocumentSha256: srcHash, DocumentId: sourceId.ToString("D"), Quote: "V4: mở.")]
        };
        var validator = new AcademicAutoValidator(new StaticSupportedProvider(),
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "model-a", UseResponsesApi = false });
        var priorRejectedDiag = "blk_q: localized candidate did not pass complete source revalidation; original block remains authoritative [op=00000000-0000-0000-0000-000000000001]";
        var lessonRejected = new BlueprintLesson(Guid.NewGuid(), "Ngữ văn", "T", "S", "O", [], "C1", "L1", "text", false,
            sourceId, "source.pdf", srcHash, "bk_1", "pg_1", "p1")
        {
            SchemaVersion = 1,
            Blocks = [quizBlock],
            ClaimEvidence = [claim],
            AutomaticValidationDiagnostics = [priorRejectedDiag]
        };

        Assert.False(validator.HasEligibleRepair([lessonRejected], blockIds: null));
        Assert.False(AcademicAutoValidator.EvaluateRepairEligibility([lessonRejected], lessonRejected, quizBlock, claim).Eligible);
        Assert.True(validator.HasEligibleRepair([lessonRejected], blockIds: ["blk_q"]));
        Assert.True(AcademicAutoValidator.EvaluateRepairEligibility([lessonRejected], lessonRejected, quizBlock, claim, allowPriorCandidateRetry: true).Eligible);

        var lessonTechFail = lessonRejected with
        {
            AutomaticValidationDiagnostics = [priorRejectedDiag, "blk_q: verifier unavailable or invalid result (verifier timed out)"]
        };
        Assert.False(validator.HasEligibleRepair([lessonTechFail], blockIds: ["blk_q"]));
        Assert.False(AcademicAutoValidator.EvaluateRepairEligibility([lessonTechFail], lessonTechFail, quizBlock, claim, allowPriorCandidateRetry: true).Eligible);
    }

    [Fact]
    public void Rejected_candidate_technical_diagnostic_does_not_mask_unresolved_original_claim()
    {
        var sourceId = Guid.NewGuid();
        var srcHash = new string('b', 64);
        var blk = new LessonBlock("blk_s", "section", "ready", "", JsonSerializer.SerializeToElement(new { body = "Hệ lỗi." }), [], "Hệ lỗi.", null, null, null);
        var claim = new BlueprintClaimEvidence("blk_s", "Hệ lỗi.", "INCONCLUSIVE", "UNREVIEWED",
            sourceId, "math.pdf", "p6", "Bài toán.", null, null, null)
        {
            MachineOutcome = "partial",
            MachineRationale = "Phương trình đầu chứa chữ.",
            MachineSourceHash = srcHash,
            MachinePayloadHash = AcademicAutoValidator.PayloadHash(blk)
        };
        var rejectedDiag = "blk_s: localized candidate did not pass complete source revalidation; original block remains authoritative [op=1044c54c-8e49-47d7-b9e1-5be1efa6f53c; stage=candidate_claim_revalidation; classification=technical; result=NOT_RUN; outcome=none; evidence=none; rationale=]";
        var lesson = new BlueprintLesson(Guid.NewGuid(), "Toán", "T", "S", "O", [], "C1", "L1", "Hệ lỗi.", false,
            sourceId, "math.pdf", srcHash, "bk_1", "pg_1", "p6")
        {
            SchemaVersion = 1,
            Blocks = [blk],
            ClaimEvidence = [claim],
            AutomaticValidationDiagnostics = [rejectedDiag]
        };
        var summary = BlueprintReviewPolicy.Build([lesson], null, "S", "79", 2027, true);
        Assert.Equal(1, summary.ClaimNeedsReview);
        Assert.Contains(summary.Exceptions, e => e.Kind == "CLAIM" && e.BlockId == "blk_s");
        Assert.Single(summary.TechnicalFailures);
        Assert.False(summary.CanApprove);
        Assert.False(summary.CanPublish);

        // A direct failure verifying the accepted original block itself stays classified as system diagnostic.
        var directLesson = lesson with
        {
            AutomaticValidationDiagnostics = ["blk_s: verifier unavailable or invalid result (verifier timed out)"]
        };
        var directSummary = BlueprintReviewPolicy.Build([directLesson], null, "S", "79", 2027, true);
        Assert.Equal(0, directSummary.ClaimNeedsReview);
        Assert.Single(directSummary.TechnicalFailures);
    }

    [Fact]
    public void Section_repair_invariants_reject_dangling_latex_and_cross_problem_variable_substitution()
    {
        var origBody = "Gọi \\(x\\) là giá vé người lớn và \\(y\\) là giá vé trẻ em, tính bằng đồng. \\[\\begin{cases}x+y \\text{ lỗi}\\\\nx+(N-n)y=T\\end{cases}\\]";
        var before = new LessonBlock("blk_m", "section", "ready", "", JsonSerializer.SerializeToElement(new
        {
            subsections = new[] { new { heading = "H", focus = "Bài toán vé.", body = origBody } }
        }), [], origBody, null, null, null);

        var validBody = "Gọi \\(x\\) là giá vé người lớn và \\(y\\) là giá vé trẻ em, tính bằng đồng. \\[\\begin{cases}x+y=N\\\\ax+by=T\\end{cases}\\]";
        var validAfter = before with
        {
            Text = validBody,
            Payload = JsonSerializer.SerializeToElement(new
            {
                subsections = new[] { new { heading = "H", focus = "Bài toán vé.", body = validBody } }
            })
        };
        Assert.True(AcademicAutoValidator.PreservesSectionRepairInvariants(before, validAfter));

        var danglingLatex = "Gọi \\(x\\) là giá vé người lớn. \\[\\begin{cases}3x+2y=55\\\\2x+3y=45\\end{cases}\\] thêm chữ.\\]";
        Assert.False(AcademicAutoValidator.HasBalancedLatexDelimiters(danglingLatex));
        var danglingAfter = before with
        {
            Text = danglingLatex,
            Payload = JsonSerializer.SerializeToElement(new
            {
                subsections = new[] { new { heading = "H", focus = "Bài toán vé.", body = danglingLatex } }
            })
        };
        Assert.False(AcademicAutoValidator.PreservesSectionRepairInvariants(before, danglingAfter));

        var crossProblem = "Gọi \\(x\\) là giá vé người lớn, \\(y\\) là giá vé trẻ em. \\[\\begin{cases}3x+2y=55\\\\2x+3y=45\\end{cases}\\] trong đó \\(x\\) là giá một quyển vở và \\(y\\) là giá một chiếc bút.";
        Assert.True(AcademicAutoValidator.HasConflictingVariableDefinitions(origBody, crossProblem));
        var crossAfter = before with
        {
            Text = crossProblem,
            Payload = JsonSerializer.SerializeToElement(new
            {
                subsections = new[] { new { heading = "H", focus = "Bài toán vé.", body = crossProblem } }
            })
        };
        Assert.False(AcademicAutoValidator.PreservesSectionRepairInvariants(before, crossAfter));
    }

    [Fact]
    public void Coverage_candidate_selection_preserves_compact_subanswer_block_in_top_eight()
    {
        var sourceId = Guid.NewGuid();
        var srcHash = new string('c', 64);
        var excerpt = "Answer key\nE1: Six. E2: 8:00 a.m. E3: Because he had a music lesson. E4: watered. E5: Six tomato seedlings were planted by them.";
        var manifest = SourceCoverageManifest.BuildFromLines([new SourceExtractedLine(1, "Answer key"), new SourceExtractedLine(1, "E1: Six. E2: 8:00 a.m. E3: Because he had a music lesson. E4: watered. E5: Six tomato seedlings were planted by them.")], 1, srcHash, sourceId.ToString("D"), "bk_e");
        var ansItem = manifest.Items.Single(i => i.ContentType == "ANSWER");

        var blocks = new List<LessonBlock>();
        void AddValid(string id, string type, string text)
        {
            var blk = new LessonBlock(id, type, "ready", "", JsonSerializer.SerializeToElement(new { text }), [], text, null, null, null);
            blocks.Add(blk);
        }

        // 8 long prose blocks repeating E1/E2/E3/E5 tokens would crowd out the compact E4 block without set-cover.
        for (var i = 1; i <= 8; i++)
            AddValid($"blk_long_{i}", "section", new string('x', 800) + " Answer key E1: Six. E2: 8:00 a.m. E3: Because he had a music lesson. E5: Six tomato seedlings were planted by them.");
        AddValid("blk_e4_quiz", "quiz", "Question E4 Choose watered. E4: watered.");

        var lesson = new BlueprintLesson(Guid.NewGuid(), "Tiếng Anh", "T", "S", "O", [], "C1", "L1", "text", false,
            sourceId, "eng.pdf", srcHash, "bk_e", "pg_e", "p1")
        {
            SchemaVersion = 1, Blocks = blocks.ToArray(), SourceManifest = manifest
        };
        // These synthetic verdicts make blocks eligible for ranking; they do not assert
        // that the source answer key is fully covered.
        var claims = BlueprintBook.ClaimsForReview(lesson).Select(claim =>
            AcademicAutoValidator.Apply(lesson, claim, blocks.Single(b => b.Id == claim.BlockId),
                new("supported", "SOURCE_PARAPHRASED", "Fixture claim for candidate ranking.",
                    [new(ansItem.ItemId, 1, "E1: Six.")]), "test")).ToArray();
        lesson = lesson with { ClaimEvidence = claims };
        var preferred = blocks.Select(b => "pg_e/" + b.Id).ToArray();
        var selected = AcademicAutoValidator.SelectCoverageCandidates([lesson], excerpt, preferred);
        Assert.Equal(8, selected.Count);
        Assert.Contains(selected, s => s.id == "pg_e/blk_e4_quiz");
    }

    [Fact]
    public void PhaseD_repair_eligibility_integrates_classification_failure_types_and_phase_c_defects()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('f', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [
                new SourceExtractedLine(1, "Minh went home at 11:30 a.m. because he had a music lesson."),
                new SourceExtractedLine(2, "Công suất P = U × I. Với điện trở ohmic, có thể suy ra P = I²R hoặc P = U²/R.")
            ],
            2, hash, sourceId.ToString("D"), "bk_pd");
        var engItem = manifest.Items[0];
        var physItem = manifest.Items[1];

        var physCard = Block("phys_ohm", "P = I²R và P = U²/R.");
        var physCallout = Block("phys_call", "Có I và R thì dùng P = I²R; có U và R thì dùng P = U²/R.");
        var physExample = Block("phys_ex", "Ví dụ: 2 kW × 3 h = 6 kWh.");
        var engTense = Block("eng_tense", "Nếu trả lời Minh gets home at 11:30 a.m. thì cấu trúc này đúng.");
        var litInterp = Block("lit_ctx", "Hình ảnh chiếc lá gợi nhắc ký ức bình dị.");
        var validBlock = Block("valid_1", "Minh went home at 11:30 a.m.");

        var physLesson = new BlueprintLesson(Guid.NewGuid(), "Vật lí", "Công suất điện", "S", "O", [], "C1", "L1", "Body",
            false, sourceId, "phys.pdf", hash, "bk_pd", "pg_phys", "p2")
        {
            Blocks = [physCard, physCallout, physExample],
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var engLesson = new BlueprintLesson(Guid.NewGuid(), "Tiếng Anh", "Đọc hiểu tiếng Anh", "S", "O", [], "C1", "L2", "Body",
            false, sourceId, "eng.pdf", hash, "bk_pd", "pg_eng", "p1")
        {
            Blocks = [engTense, validBlock],
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var litLesson = new BlueprintLesson(Guid.NewGuid(), "Ngữ văn", "Đọc hiểu văn bản", "S", "O", [], "C1", "L3", "Body",
            false, sourceId, "lit.pdf", hash, "bk_pd", "pg_lit", "p1")
        {
            Blocks = [litInterp],
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };

        BlueprintClaimEvidence Claim(BlueprintLesson l, LessonBlock b, string outcome, string rationale,
            SourceManifestItem? src = null, string origin = "SOURCE_DERIVED") =>
            AcademicAutoValidator.Apply(l,
                BlueprintBook.ClaimsForReview(l).Single(c => c.BlockId == b.Id),
                b,
                new(outcome, origin, rationale, src is null ? [] : [new(src.ItemId, src.PdfPage, src.RawText)]),
                "fixture");

        // Phase C Physics suffix phrasing ("Applicability condition missing") + anaphoric ("omits that condition")
        var cOhm1 = Claim(physLesson, physCard, "partial",
            "Applicability condition missing: the supplied source limits derived forms P = I²R / P = U²/R to ohmic resistors, but this block omits that condition.",
            physItem);
        var eOhm1 = AcademicAutoValidator.EvaluateRepairEligibility([physLesson], physLesson, physCard, cOhm1);
        Assert.True(eOhm1.Eligible);
        Assert.Equal("CONFIRMED_CONTENT_DEFECT", eOhm1.Category);
        Assert.Contains("Subject constraint (Physics)", eOhm1.Reason);

        var cOhm2 = Claim(physLesson, physCallout, "partial",
            "The callout omits that condition for ohmic resistors.", physItem);
        var eOhm2 = AcademicAutoValidator.EvaluateRepairEligibility([physLesson], physLesson, physCallout, cOhm2);
        Assert.True(eOhm2.Eligible);
        Assert.Equal("CONFIRMED_CONTENT_DEFECT", eOhm2.Category);

        // English tense/meaning mismatch
        var cTense = Claim(engLesson, engTense, "partial",
            "Đoạn nêu “Minh gets home” cho sự kiện Minh went home làm lệch nghĩa và sai thì quá khứ.", engItem);
        var eTense = AcademicAutoValidator.EvaluateRepairEligibility([engLesson], engLesson, engTense, cTense);
        Assert.True(eTense.Eligible);
        Assert.Equal("CONFIRMED_CONTENT_DEFECT", eTense.Category);
        Assert.Contains("Subject constraint (English)", eTense.Reason);

        // Valid AI_ENRICHMENT illustrative example -> retained without rewriting
        var cEnrich = Claim(physLesson, physExample, "partial",
            "Đây là ví dụ minh họa tự tạo không có số liệu trong PDF.", physItem, "AI_ENRICHMENT");
        var eEnrich = AcademicAutoValidator.EvaluateRepairEligibility([physLesson], physLesson, physExample, cEnrich);
        Assert.False(eEnrich.Eligible);
        Assert.Equal("VALID_ENRICHMENT_REVIEW", eEnrich.Category);

        // Technical failure -> never converted to repair
        var cTech = BlueprintBook.ClaimsForReview(engLesson).Single(c => c.BlockId == engTense.Id) with
        {
            MachineResult = "INCONCLUSIVE", MachineOutcome = "technical_failure", MachineRationale = "timeout"
        };
        var eTech = AcademicAutoValidator.EvaluateRepairEligibility([engLesson], engLesson, engTense, cTech);
        Assert.False(eTech.Eligible);
        Assert.Equal("TECHNICAL_FAILURE", eTech.Category);

        // Stale/incompatible contradiction -> must revalidate before repair
        var cStaleWrong = Claim(engLesson, engTense, "contradicted", "Wrong claim.", engItem);
        cStaleWrong = cStaleWrong with
        {
            MachineVerifierVersion = cStaleWrong.MachineVerifierVersion.Replace("/phase-c-policy-3/", "/phase-c-policy-2/", StringComparison.Ordinal)
        };
        cStaleWrong = cStaleWrong with { MachineContentHash = AcademicAutoValidator.RecordHash(cStaleWrong) };
        var eStale = AcademicAutoValidator.EvaluateRepairEligibility([engLesson], engLesson, engTense, cStaleWrong);
        Assert.False(eStale.Eligible);
        Assert.Equal("STALE_OR_INCOMPATIBLE_EVIDENCE", eStale.Category);

        // Retrieval / evidence gap -> never repair content when source evidence is missing
        var cNoEv = BlueprintBook.ClaimsForReview(engLesson).Single(c => c.BlockId == engTense.Id) with
        {
            MachineResult = "INCONCLUSIVE", MachineOutcome = "insufficient", MachineRationale = "Missing retrieved source.", EvidencePointers = []
        };
        var eNoEv = AcademicAutoValidator.EvaluateRepairEligibility([engLesson], engLesson, engTense, cNoEv);
        Assert.False(eNoEv.Eligible);
        Assert.Equal("RETRIEVAL_OR_EVIDENCE_GAP", eNoEv.Category);

        // Genuine ambiguity -> retained for human review
        var cAmb = Claim(litLesson, litInterp, "insufficient",
            "Cần người có chuyên môn xác nhận cách hiểu ẩn dụ này; chưa đủ căn cứ.", engItem);
        var eAmb = AcademicAutoValidator.EvaluateRepairEligibility([litLesson], litLesson, litInterp, cAmb);
        Assert.False(eAmb.Eligible);
        Assert.Equal("GENUINE_AMBIGUITY", eAmb.Category);

        // Valid VERIFIED claim -> preserved without repair
        var cValid = Claim(engLesson, validBlock, "supported", "Khớp nguồn hoàn toàn.", engItem);
        var eValid = AcademicAutoValidator.EvaluateRepairEligibility([engLesson], engLesson, validBlock, cValid);
        Assert.False(eValid.Eligible);
        Assert.Equal("ALREADY_VERIFIED", eValid.Category);
    }

    [Fact]
    public void PhaseD_quiz_structure_and_numeric_formula_invariants_reject_unrelated_edits()
    {
        LessonBlock Quiz(params object[] questions) => new("q1", "quiz", "ready", "",
            JsonSerializer.SerializeToElement(new { questions }), [], "quiz text", null);

        var origQuiz = Quiz(
            new { question_id = "q-1", question = "Find x.", options = new { A = "1", B = "2" }, correct_answer = "A", explanation = "Old." },
            new { question_id = "q-2", question = "Find y.", options = new { A = "3", B = "4" }, correct_answer = "B", explanation = "Keep." });
        var validEdit = Quiz(
            new { question_id = "q-1", question = "Find x.", options = new { A = "1", B = "2" }, correct_answer = "B", explanation = "Updated explanation." },
            new { question_id = "q-2", question = "Find y.", options = new { A = "3", B = "4" }, correct_answer = "B", explanation = "Keep." });
        var droppedQuestion = Quiz(
            new { question_id = "q-1", question = "Find x.", options = new { A = "1", B = "2" }, correct_answer = "A", explanation = "Old." });
        var changedPrompt = Quiz(
            new { question_id = "q-1", question = "Find z instead.", options = new { A = "1", B = "2" }, correct_answer = "A", explanation = "Old." },
            new { question_id = "q-2", question = "Find y.", options = new { A = "3", B = "4" }, correct_answer = "B", explanation = "Keep." });
        var changedOptionKey = Quiz(
            new { question_id = "q-1", question = "Find x.", options = new { A = "1", C = "2" }, correct_answer = "A", explanation = "Old." },
            new { question_id = "q-2", question = "Find y.", options = new { A = "3", B = "4" }, correct_answer = "B", explanation = "Keep." });

        Assert.True(AcademicAutoValidator.PreservesQuizStructureInvariants(origQuiz, validEdit, requireSamePrompt: true));
        Assert.False(AcademicAutoValidator.PreservesQuizStructureInvariants(origQuiz, droppedQuestion, requireSamePrompt: true));
        Assert.False(AcademicAutoValidator.PreservesQuizStructureInvariants(origQuiz, changedPrompt, requireSamePrompt: true));
        Assert.True(AcademicAutoValidator.PreservesQuizStructureInvariants(origQuiz, changedPrompt, requireSamePrompt: false));
        Assert.False(AcademicAutoValidator.PreservesQuizStructureInvariants(origQuiz, changedOptionKey, requireSamePrompt: false));

        var beforeFormula = Block("p1", "Có P = I²R = 24 W và P = U²/R.");
        var addedOhmic = Block("p1", "Với điện trở ohmic, có P = I²R = 24 W và P = U²/R.");
        var droppedFormula = Block("p1", "Với điện trở ohmic, dùng công suất P = 24 W.");
        var droppedNumber = Block("p1", "Với điện trở ohmic, có P = I²R và P = U²/R.");
        Assert.True(AcademicAutoValidator.PreservesNumericAndFormulaTokens(beforeFormula, addedOhmic));
        Assert.False(AcademicAutoValidator.PreservesNumericAndFormulaTokens(beforeFormula, droppedFormula));
        Assert.False(AcademicAutoValidator.PreservesNumericAndFormulaTokens(beforeFormula, droppedNumber));
    }

    [Fact]
    public async Task PhaseD_integrated_repair_commits_valid_candidate_revalidates_sibling_and_preserves_unaffected_and_human_gate()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('a', 64);
        const string sourceText = "Công suất P = U × I (W). Với điện trở ohmic, có thể suy ra P = I²R hoặc P = U²/R.";
        var manifest = SourceCoverageManifest.BuildFromLines(
            [new SourceExtractedLine(1, sourceText)], 1, hash, sourceId.ToString("D"), "bk_pd_e2e");
        var item = Assert.Single(manifest.Items);

        var target = Block("b_target", "Dùng P = I²R và P = U²/R để tính.");
        var sibling = new LessonBlock("b_sib", "callout", "ready", "",
            JsonSerializer.SerializeToElement(new { text = "Kiểm tra đơn vị W.", bridge_text = "Sau phần công thức, hãy kiểm tra đơn vị W." }),
            [], "Kiểm tra đơn vị W.", null);
        var unaffected = Block("b_ok", "P = U × I có đơn vị watt (W).");
        var lesson = Lesson("Vật lí", "Công suất điện", "1", "Body", "bk_pd_e2e", hash, sourceId, target, sibling, unaffected) with
        {
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };

        // Pre-seed: target is partial missing ohmic condition; sibling references target via INTERNAL_BOOK_BLOCK; unaffected is already VERIFIED.
        var initialClaims = BlueprintBook.ClaimsForReview(lesson);
        var targetClaim = AcademicAutoValidator.Apply(lesson, initialClaims.Single(c => c.BlockId == "b_target"), target,
            new("partial", "SOURCE_DERIVED",
                "Applicability condition missing: the supplied source limits derived forms P = I²R / P = U²/R to ohmic resistors, but this block omits that condition.",
                [new(item.ItemId, 1, sourceText)]), "fixture");
        var siblingCtx = AcademicAutoValidator.BuildInternalBookContext(lesson, 1, sibling);
        var siblingClaim = AcademicAutoValidator.ApplyWithInternalContext(lesson, initialClaims.Single(c => c.BlockId == "b_sib"), sibling,
            new("supported", "SOURCE_PARAPHRASED", "Matches target.", [new(item.ItemId, 1, sourceText)])
            { InternalEvidence = [new(siblingCtx.First(c => c.Relation == "preceding").Reference)] }, "fixture", siblingCtx);
        var unaffectedClaim = AcademicAutoValidator.Apply(lesson, initialClaims.Single(c => c.BlockId == "b_ok"), unaffected,
            new("supported", "SOURCE_PARAPHRASED", "Already verified.", [new(item.ItemId, 1, sourceText)]), "fixture");
        lesson = lesson with { ClaimEvidence = [targetClaim, siblingClaim, unaffectedClaim] };

        const string repairedText = "Với điện trở ohmic, dùng P = I²R và P = U²/R để tính.";
        var recovery = new PhaseDSafeRecoveryStub("b_target", repairedText, 3);
        var provider = new PhaseDVerifierStub(
            new("supported", "SOURCE_PARAPHRASED", "Repaired block includes ohmic condition.", [new(item.ItemId, 1, sourceText)]));
        const string keyName = "TPAI_PHASED_FIXTURE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None,
                generator: recovery, verifyCoverage: false, repairOnly: true, repairBlockIds: ["b_target"]));

            Assert.Equal(1, recovery.Proposals);
            Assert.Equal(1, recovery.Commits);
            Assert.Equal(repairedText, result.Blocks.Single(b => b.Id == "b_target").Text);
            Assert.Equal("VERIFIED", result.ClaimEvidence.Single(c => c.BlockId == "b_target").MachineResult);
            Assert.Equal("VERIFIED", result.ClaimEvidence.Single(c => c.BlockId == "b_sib").MachineResult);
            // Unaffected VERIFIED block kept its exact prior record hash and did not trigger unnecessary revalidation.
            Assert.Equal(unaffectedClaim.MachineContentHash, result.ClaimEvidence.Single(c => c.BlockId == "b_ok").MachineContentHash);
            // Human review/approval/publication remains separate and NOT auto-approved.
            Assert.Equal("UNREVIEWED", result.ClaimEvidence.Single(c => c.BlockId == "b_target").ReviewerDecision);
            Assert.Contains(result.AutomaticValidationActions, a => a.Contains("committed at book revision 4"));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData(true)]  // Candidate drops existing formula/number -> rejected before commit
    [InlineData(false)] // Candidate fails academic revalidation -> rejected before commit
    public async Task PhaseD_integrated_repair_rejects_bad_candidate_and_preserves_original_block(bool dropFormula)
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('b', 64);
        const string sourceText = "Công suất P = U × I (W). Với điện trở ohmic, có thể suy ra P = I²R hoặc P = U²/R.";
        var manifest = SourceCoverageManifest.BuildFromLines(
            [new SourceExtractedLine(1, sourceText)], 1, hash, sourceId.ToString("D"), "bk_pd_rej");
        var item = Assert.Single(manifest.Items);

        const string originalText = "Dùng P = I²R và P = U²/R với 24 W.";
        var target = Block("b_target", originalText);
        var lesson = Lesson("Vật lí", "Công suất điện", "1", "Body", "bk_pd_rej", hash, sourceId, target) with
        {
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), target,
            new("partial", "SOURCE_DERIVED",
                "Applicability condition missing: the supplied source limits derived forms P = I²R / P = U²/R to ohmic resistors, but this block omits that condition.",
                [new(item.ItemId, 1, sourceText)]), "fixture");
        lesson = lesson with { ClaimEvidence = [claim] };

        var candidateText = dropFormula
            ? "Với điện trở ohmic, chỉ ghi công suất điện."
            : "Với điện trở ohmic, dùng P = I²R và P = U²/R với 24 W nhưng tính sai đơn vị.";
        var recovery = new PhaseDSafeRecoveryStub("b_target", candidateText, 5);
        var provider = new PhaseDVerifierStub(
            new("contradicted", "SOURCE_DERIVED", "Candidate introduced a unit error.", [new(item.ItemId, 1, sourceText)]));
        const string keyName = "TPAI_PHASED_REJ_FIXTURE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            var result = Assert.Single(await validator.ValidateAsync([lesson], CancellationToken.None,
                generator: recovery, verifyCoverage: false, repairOnly: true, repairBlockIds: ["b_target"]));

            Assert.Equal(1, recovery.Proposals);
            Assert.Equal(0, recovery.Commits);
            Assert.Equal(originalText, result.Blocks.Single(b => b.Id == "b_target").Text);
            Assert.NotEmpty(result.AutomaticValidationDiagnostics);
            if (dropFormula)
            {
                Assert.Equal(0, provider.Calls);
                Assert.Contains(result.AutomaticValidationDiagnostics, d => d.Contains("classification=preservation_rejected"));
            }
            else
            {
                Assert.Contains(result.AutomaticValidationDiagnostics, d => d.Contains("candidate_claim_revalidation"));
            }
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task PhaseE_multisubject_bridge_routing_vietnamese_tense_order_and_deeptutor_allow_bridge_flag()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('c', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [new SourceExtractedLine(1, "On Saturday Minh went home at 11:30 a.m. Yesterday Hoa watered the plants.")],
            1, hash, sourceId.ToString("D"), "bk_pe");
        var item = Assert.Single(manifest.Items);
        var callout = new LessonBlock("c_br", "callout", "ready", "",
            JsonSerializer.SerializeToElement(new { body = "Yesterday -> watered.", bridge_text = "The next diagram explains." }),
            [], "Yesterday -> watered.", null);
        var cards = new LessonBlock("fc_br", "flash_cards", "ready", "",
            JsonSerializer.SerializeToElement(new { cards = new[] { new { front = "water", back = "watered" } }, bridge_text = "Ôn thay đổi chính tả." }),
            [], "water\nwatered", null);
        var sec = Block("sec_tense", "Nếu trả lời Minh gets home at 11:30 a.m. thì cấu trúc này đúng.");
        var lesson = new BlueprintLesson(Guid.NewGuid(), "Tiếng Anh", "English 9", "S", "O", [], "C1", "L1", "Body",
            false, sourceId, "eng.pdf", hash, "bk_pe", "pg_1", "p1")
        {
            Blocks = [callout, cards, sec], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash
        };

        var claims = BlueprintBook.ClaimsForReview(lesson);
        var cCallout = AcademicAutoValidator.Apply(lesson, claims.Single(c => c.BlockId == "c_br"), callout,
            new("contradicted", "SOURCE_DERIVED",
                "The callout’s grammar explanation is correct: water becomes watered. The bridge text wrongly says the next block is a diagram.",
                [new(item.ItemId, 1, item.RawText)]), "fixture");
        var eCallout = AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, callout, cCallout);
        Assert.True(eCallout.Eligible);
        Assert.Equal("BRIDGE_ONLY", eCallout.Category);
        Assert.Contains("Revise ONLY bridge_text", eCallout.Reason);

        var cCards = AcademicAutoValidator.Apply(lesson, claims.Single(c => c.BlockId == "fc_br"), cards,
            new("partial", "SOURCE_DERIVED",
                "Các thẻ đều đúng: water chuyển thành watered. Bridge nói sẽ ôn cách thêm -ed và thay đổi chính tả nhưng không có trong thẻ.",
                [new(item.ItemId, 1, item.RawText)]), "fixture");
        var eCards = AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, cards, cCards);
        Assert.True(eCards.Eligible);
        Assert.Equal("BRIDGE_ONLY", eCards.Category);

        var cTense = AcademicAutoValidator.Apply(lesson, claims.Single(c => c.BlockId == "sec_tense"), sec,
            new("partial", "SOURCE_DERIVED",
                "Đoạn nêu “Minh gets home” cho việc Minh went home; vì vậy hướng dẫn này làm lệch nghĩa.",
                [new(item.ItemId, 1, item.RawText)]), "fixture");
        var eTense = AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, sec, cTense);
        Assert.True(eTense.Eligible);
        Assert.Equal("CONFIRMED_CONTENT_DEFECT", eTense.Category);

        var captured = new List<string>();
        var handler = new CaptureDeepTutorHandler(captured);
        var uEnv = "TPAI_DT_U_" + Guid.NewGuid().ToString("N");
        var pEnv = "TPAI_DT_P_" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable(uEnv, "fixture-user");
        Environment.SetEnvironmentVariable(pEnv, "fixture-pass");
        try
        {
            var op1 = Guid.NewGuid();
            var op2 = Guid.NewGuid();
            var client = new DeepTutorClient(new System.Net.Http.HttpClient(handler, disposeHandler: false),
                new DeepTutorOptions { BaseUrl = "http://dt.invalid", UsernameEnv = uEnv, PasswordEnv = pEnv });
            await client.ProposeBlockRegenerationCandidateAsync("bk", "pg", "c_br", eCallout.Reason, 2, op1, CancellationToken.None);
            await client.ProposeBlockRegenerationCandidateAsync("bk", "pg", "sec_tense", eTense.Reason, 2, op2, CancellationToken.None);
            Assert.Equal(2, captured.Count);
            using var d1 = JsonDocument.Parse(captured[0]);
            Assert.True(d1.RootElement.GetProperty("params_override").GetProperty("_allow_bridge_edit").GetBoolean());
            using var d2 = JsonDocument.Parse(captured[1]);
            Assert.False(d2.RootElement.GetProperty("params_override").TryGetProperty("_allow_bridge_edit", out _));
        }
        finally
        {
            Environment.SetEnvironmentVariable(uEnv, null);
            Environment.SetEnvironmentVariable(pEnv, null);
        }
    }

    private sealed class CaptureDeepTutorHandler(List<string> bodies) : System.Net.Http.HttpMessageHandler
    {
        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken ct)
        {
            var body = await request.Content!.ReadAsStringAsync(ct);
            if (!request.RequestUri!.AbsolutePath.Contains("propose", StringComparison.OrdinalIgnoreCase))
            {
                var loginRes = new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new System.Net.Http.StringContent("{\"ok\":true}", System.Text.Encoding.UTF8, "application/json")
                };
                loginRes.Headers.Add("Set-Cookie", "dt_session=fixture; Path=/");
                return loginRes;
            }
            bodies.Add(body);
            using var reqDoc = JsonDocument.Parse(body);
            var opId = reqDoc.RootElement.GetProperty("operation_id").GetGuid();
            var blockId = reqDoc.RootElement.GetProperty("block_id").GetString()!;
            var json = JsonSerializer.Serialize(new
            {
                operation_id = opId,
                status = "PROPOSED",
                book_revision = 2,
                original_block_hash = new string('1', 64),
                candidate_hash = new string('2', 64),
                candidate = new { id = blockId, type = "callout", status = "ready", title = "", payload = new { body = "x" } }
            });
            return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class PhaseDVerifierStub(AcademicAutoValidator.Verdict verdict) : System.Net.Http.HttpMessageHandler, System.Net.Http.IHttpClientFactory
    {
        public int Calls { get; private set; }
        public System.Net.Http.HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            var content = JsonSerializer.Serialize(verdict, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new System.Net.Http.StringContent(JsonSerializer.Serialize(new
                {
                    choices = new[] { new { message = new { content } } }
                }), System.Text.Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class PhaseDSafeRecoveryStub(string blockId, string candidateText, int bookRevision)
        : IAcademicContentGenerationPort, IAcademicSafeContentRecoveryPort
    {
        public int Proposals { get; private set; }
        public int Commits { get; private set; }
        private readonly string origHash = new('1', 64);
        private readonly string candHash = new('2', 64);

        public Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false) => throw new NotSupportedException();
        public Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { book = new { revision = bookRevision } }));
        public Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<AcademicBlockRecoveryResult> ProposeBlockRegenerationCandidateAsync(
            string bookId, string pageId, string id, string reason, int expectedRevision, Guid operationId, CancellationToken ct)
        {
            Proposals++;
            Assert.Equal(blockId, id);
            var candidate = JsonSerializer.SerializeToElement(new
            {
                id, type = "text", status = "ready", title = "", payload = new { body = candidateText }, source_anchors = Array.Empty<object>()
            });
            return Task.FromResult(new AcademicBlockRecoveryResult(operationId, "PROPOSED", expectedRevision, origHash, candHash, candidate));
        }
        public Task<AcademicBlockRecoveryResult> CommitBlockRegenerationCandidateAsync(
            string bookId, Guid operationId, int expectedRevision, string originalBlockHash, string candidateHash, CancellationToken ct)
        {
            Commits++;
            var candidate = JsonSerializer.SerializeToElement(new
            {
                id = blockId, type = "text", status = "ready", title = "", payload = new { body = candidateText }, source_anchors = Array.Empty<object>()
            });
            return Task.FromResult(new AcademicBlockRecoveryResult(operationId, "COMMITTED", expectedRevision + 1,
                originalBlockHash, candidateHash, candidate));
        }
    }

    [Fact]
    public void PhaseE_unseen_multisubject_content_generalizes_classification_and_repair_guards()
    {
        var cases = new[]
        {
            (Domain: "Toán học 10", Topic: "Bất đẳng thức Cô-si", ExpectedSubject: "Mathematics",
             Source: "Với a, b > 0 thì a + b >= 2*sqrt(a*b). Dấu bằng khi a = b.",
             BlockId: "u_math_1", Type: "callout", Text: "Dùng a + b >= 2*sqrt(a*b) để tìm giá trị nhỏ nhất của x + 4/x.",
             Rationale: "Applicability condition missing: the source requires a, b > 0 before applying AM-GM."),
            (Domain: "Vật lý 11", Topic: "Định luật Ôm toàn mạch", ExpectedSubject: "Physics",
             Source: "Đối với mạch điện kín gồm nguồn suất điện động E, điện trở trong r: I = E / (R + r).",
             BlockId: "u_phys_1", Type: "text", Text: "Áp dụng I = E / (R + r) để tính cường độ dòng điện mạch kín.",
             Rationale: "Đoạn văn omits that condition (mạch điện kín với điện trở ngoài R và điện trở trong r) không đổi."),
            (Domain: "Tiếng Anh 10", Topic: "Second conditional", ExpectedSubject: "English",
             Source: "If I had more time, I would visit the museum yesterday -> incorrect tense mixing.",
             BlockId: "u_eng_1", Type: "section", Text: "Example: If I have more time, I would read more books.",
             Rationale: "Wrong tense in the if-clause: should use past simple 'had' in second conditional."),
            (Domain: "Ngữ văn 11", Topic: "Đọc hiểu thơ hiện đại", ExpectedSubject: "Literature",
             Source: "Khổ thơ mở đầu miêu tả ánh đèn phố khuya và bước chân người lao động.",
             BlockId: "u_lit_1", Type: "section", Text: "Từ hình ảnh ánh đèn phố khuya, có thể hiểu tác giả cảm thông với người lao động.",
             Rationale: "Chưa đủ căn cứ để khẳng định duy nhất ý đồ tác giả; cần người có chuyên môn cân nhắc."),
            (Domain: "Hóa học 10", Topic: "Bảo toàn khối lượng", ExpectedSubject: "Chemistry",
             Source: "Trong phản ứng hóa học kín, tổng khối lượng chất tham gia bằng tổng khối lượng sản phẩm.",
             BlockId: "u_chem_1", Type: "text", Text: "Ví dụ tự tạo: 12 g C tác dụng đủ với 32 g O2 tạo 44 g CO2.",
             Rationale: "Ví dụ minh họa tự tạo đúng bảo toàn khối lượng nhưng không nêu nguyên văn trong PDF.")
        };

        foreach (var tc in cases)
        {
            var srcId = Guid.NewGuid();
            var hash = new string('f', 64);
            var manifest = SourceCoverageManifest.BuildFromLines([new SourceExtractedLine(1, tc.Source)], 1, hash, srcId.ToString("D"), "bk_unseen");
            var srcItem = manifest.Items[0];
            var block = new LessonBlock(tc.BlockId, tc.Type, "ready", tc.Topic,
                tc.ExpectedSubject == "Chemistry"
                    ? JsonSerializer.SerializeToElement(new { body = tc.Text, provenance = new { origin = "AI_ENRICHMENT" } })
                    : JsonSerializer.SerializeToElement(new { body = tc.Text }),
                [], tc.Text, null, null, null);
            var lesson = new BlueprintLesson(Guid.NewGuid(), tc.Domain, tc.Topic, "Skill", "Obj", [], "C1", "L1", tc.Text, false,
                srcId, "unseen.pdf", hash, "bk_unseen", "pg_unseen", "p1")
            {
                SchemaVersion = 1,
                Blocks = [block],
                SourceManifest = manifest,
                SourceCoverageManifestHash = manifest.ManifestHash
            };
            var rawClaim = BlueprintBook.ClaimsForReview(lesson).Single();
            var claim = AcademicAutoValidator.Apply(lesson, rawClaim, block,
                new("partial", tc.ExpectedSubject == "Chemistry" ? "AI_ENRICHMENT" : "SOURCE_PARAPHRASED",
                    tc.Rationale, [new(srcItem.ItemId, 1, tc.Source)]), "phasee-unseen");
            lesson = lesson with { ClaimEvidence = [claim] };

            var cls = AcademicContentClassifier.Classify(lesson, block, claim);
            Assert.Equal(tc.ExpectedSubject, cls.Subject);
            var elig = AcademicAutoValidator.EvaluateRepairEligibility([lesson], lesson, block, claim, allowPriorCandidateRetry: false);

            if (tc.ExpectedSubject == "Mathematics")
            {
                Assert.True(elig.Eligible);
                Assert.Contains("preserve", elig.Reason, StringComparison.OrdinalIgnoreCase);
            }
            else if (tc.ExpectedSubject == "Physics")
            {
                Assert.True(elig.Eligible);
                Assert.Contains("applicability", elig.Reason, StringComparison.OrdinalIgnoreCase);
            }
            else if (tc.ExpectedSubject == "English")
            {
                Assert.True(elig.Eligible);
                Assert.Equal("CONFIRMED_CONTENT_DEFECT", elig.Category);
            }
            else if (tc.ExpectedSubject == "Literature")
            {
                Assert.False(elig.Eligible);
                Assert.Equal("GENUINE_AMBIGUITY", elig.Category);
            }
            else if (tc.ExpectedSubject == "Chemistry")
            {
                Assert.False(elig.Eligible);
                Assert.Equal("VALID_ENRICHMENT_REVIEW", elig.Category);
            }
        }
    }

    [Fact]
    public async Task PhaseE_completion_preserves_prior_candidate_rejection_during_sibling_revalidation()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('a', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [new SourceExtractedLine(1, "Fact A is verified from source. Fact B is verified from source.")],
            1, hash, sourceId.ToString("D"), "bk_sib");
        var srcItem = manifest.Items[0];
        var blkA = new LessonBlock("blk_a", "text", "ready", "A",
            JsonSerializer.SerializeToElement(new { body = "Fact A is verified from source." }), [], "Fact A is verified from source.", null, null, null);
        var blkB = new LessonBlock("blk_b", "callout", "ready", "B",
            JsonSerializer.SerializeToElement(new { body = "Fact B is verified from source.", bridge_text = "Old wrong bridge." }),
            [], "Fact B is verified from source.", null, null, null);
        var priorDiag = "blk_a: localized candidate did not pass complete source revalidation; original block remains authoritative " +
                        "[op=11111111-1111-1111-1111-111111111111; stage=candidate_claim_revalidation; classification=insufficient_evidence]";
        var lesson = new BlueprintLesson(Guid.NewGuid(), "Ngữ văn 9", "Đọc hiểu", "Skill", "Obj", [], "C1", "L1", "Body", false,
            sourceId, "lit.pdf", hash, "bk_sib", "pg_sib", "p1")
        {
            SchemaVersion = 1,
            Blocks = [blkA, blkB],
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash,
            AutomaticValidationDiagnostics = [priorDiag]
        };
        var claims = BlueprintBook.ClaimsForReview(lesson);
        var claimA = AcademicAutoValidator.Apply(lesson, claims.Single(c => c.BlockId == "blk_a"), blkA,
            new("partial", "SOURCE_PARAPHRASED", "Needs review.", [new(srcItem.ItemId, 1, srcItem.RawText)]), "model-x");
        var claimB = AcademicAutoValidator.Apply(lesson, claims.Single(c => c.BlockId == "blk_b"), blkB,
            new("partial", "SOURCE_PARAPHRASED", "Body is correct. Bridge text does not match next block.",
                [new(srcItem.ItemId, 1, srcItem.RawText)]), "model-x");
        lesson = lesson with { ClaimEvidence = [claimA, claimB] };

        var validator = new AcademicAutoValidator(
            new LocalHttpFactory(new SiblingVerdictHandler(srcItem.ItemId)),
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "model-x", UseResponsesApi = false });
        var result = await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false,
            repairOnly: true, repairBlockIds: ["blk_a"], generator: new PhaseDNoopRecoveryStub());

        Assert.Contains(result[0].AutomaticValidationDiagnostics, d => d.Contains("op=11111111-1111-1111-1111-111111111111", StringComparison.Ordinal));
    }

    [Fact]
    public void PhaseE_completion_outdated_no_progress_allows_single_bridge_retry_but_blocks_current_capability_and_non_bridge()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('b', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [new SourceExtractedLine(1, "Yesterday, Hoa (water / watered) the plants. E4: watered.")],
            1, hash, sourceId.ToString("D"), "bk_np");
        var srcItem = manifest.Items[0];
        var bridgeBlk = new LessonBlock("blk_br", "flash_cards", "ready", "Past",
            JsonSerializer.SerializeToElement(new
            {
                cards = new[] { new { front = "water?", back = "watered", hint = "" } },
                bridge_text = "Promises spelling changes."
            }), [], "water? watered", null, null, null);
        var contentBlk = new LessonBlock("blk_ct", "section", "ready", "Tense",
            JsonSerializer.SerializeToElement(new { body = "Minh gets home at 11:30 a.m." }),
            [], "Minh gets home at 11:30 a.m.", null, null, null);
        var baseLesson = new BlueprintLesson(Guid.NewGuid(), "Tiếng Anh 9", "Past simple", "Skill", "Obj", [], "C1", "L1", "Body", false,
            sourceId, "eng.pdf", hash, "bk_np", "pg_np", "p1")
        {
            SchemaVersion = 1,
            Blocks = [bridgeBlk, contentBlk],
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var claims = BlueprintBook.ClaimsForReview(baseLesson);
        var brClaim = AcademicAutoValidator.Apply(baseLesson, claims.Single(c => c.BlockId == "blk_br"), bridgeBlk,
            new("partial", "SOURCE_DERIVED", "Cards are correct. Bridge says it reviews spelling changes not in the cards.",
                [new(srcItem.ItemId, 1, srcItem.RawText)]), "model-x");
        var ctClaim = AcademicAutoValidator.Apply(baseLesson, claims.Single(c => c.BlockId == "blk_ct"), contentBlk,
            new("partial", "SOURCE_DERIVED", "Wrong tense: 'gets home' instead of 'went home'.",
                [new(srcItem.ItemId, 1, srcItem.RawText)]), "model-x");
        var legacyBrNoProgress = $"blk_br: localized repair stopped, no progress (payload {AcademicAutoValidator.PayloadHash(bridgeBlk)})";
        var currentBrNoProgress = $"blk_br: localized repair stopped, no progress (payload {AcademicAutoValidator.PayloadHash(bridgeBlk)}; capability {AcademicAutoValidator.BridgeRepairCapabilityVersion})";
        var legacyCtNoProgress = $"blk_ct: localized repair stopped, no progress (payload {AcademicAutoValidator.PayloadHash(contentBlk)})";

        var lessonLegacy = baseLesson with { ClaimEvidence = [brClaim, ctClaim], AutomaticValidationActions = [legacyBrNoProgress, legacyCtNoProgress] };
        // Outdated no-progress WITHOUT RepairOnly stays blocked.
        Assert.False(AcademicAutoValidator.EvaluateRepairEligibility([lessonLegacy], lessonLegacy, bridgeBlk, brClaim, allowPriorCandidateRetry: false).Eligible);
        // Outdated no-progress WITH RepairOnly + BRIDGE_ONLY is safely eligible for reconsideration.
        var retried = AcademicAutoValidator.EvaluateRepairEligibility([lessonLegacy], lessonLegacy, bridgeBlk, brClaim, allowPriorCandidateRetry: true);
        Assert.True(retried.Eligible);
        Assert.Equal("BRIDGE_ONLY", retried.Category);
        // Non-bridge defect with legacy no-progress stays blocked even under RepairOnly.
        Assert.False(AcademicAutoValidator.EvaluateRepairEligibility([lessonLegacy], lessonLegacy, contentBlk, ctClaim, allowPriorCandidateRetry: true).Eligible);
        // Current capability no-progress stays strictly blocked even under RepairOnly + BRIDGE_ONLY.
        var lessonCurrent = baseLesson with { ClaimEvidence = [brClaim, ctClaim], AutomaticValidationActions = [currentBrNoProgress] };
        Assert.False(AcademicAutoValidator.EvaluateRepairEligibility([lessonCurrent], lessonCurrent, bridgeBlk, brClaim, allowPriorCandidateRetry: true).Eligible);
    }

    [Fact]
    public void PhaseE_completion_bridge_only_hint_routes_clean_body_and_blocks_body_defects()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('c', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [new SourceExtractedLine(1, "Source text for multi-subject bridge checks.")],
            1, hash, sourceId.ToString("D"), "bk_bh");
        var srcItem = manifest.Items[0];
        var blk = new LessonBlock("blk_b1", "callout", "ready", "Title",
            JsonSerializer.SerializeToElement(new { body = "Valid body content.", bridge_text = "Old bridge." }),
            [], "Valid body content.", null, null, null);
        var baseLesson = new BlueprintLesson(Guid.NewGuid(), "Toán 9", "Quadratic", "Skill", "Obj", [], "C1", "L1", "Body", false,
            sourceId, "math.pdf", hash, "bk_bh", "pg_bh", "p1")
        {
            SchemaVersion = 1,
            Blocks = [blk],
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var rawClaim = BlueprintBook.ClaimsForReview(baseLesson).Single();

        // Clean bodies with multi-subject bridge wording route to BRIDGE_ONLY.
        foreach (var cleanRat in new[]
                 {
                     "The ticket data, equations, solution, and checks are supported. However, bridge_text says a short test comes next.",
                     "Phần giải thích ngữ pháp và đáp án đúng. Câu chuyển tiếp nói phần tiếp theo là checklist nhưng đây là khối cuối.",
                     "Các câu hỏi và lời giải đều đúng. Bridge_text hứa sửa lỗi thường gặp không có ở khối sau."
                 })
        {
            var claim = AcademicAutoValidator.Apply(baseLesson, rawClaim, blk,
                new("partial", "SOURCE_DERIVED", cleanRat, [new(srcItem.ItemId, 1, srcItem.RawText)]), "model-x");
            var l = baseLesson with { ClaimEvidence = [claim] };
            var elig = AcademicAutoValidator.EvaluateRepairEligibility([l], l, blk, claim, allowPriorCandidateRetry: false);
            Assert.True(elig.Eligible, cleanRat);
            Assert.Equal("BRIDGE_ONLY", elig.Category);
        }

        // Negative controls: real body defects MUST NOT be downgraded to BRIDGE_ONLY.
        foreach (var dirtyRat in new[]
                 {
                     "Các phép tính đúng. Tuy nhiên, phần lập hệ vé có lỗi hệ phương trình. Bridge_text cũng sai thứ tự.",
                     "The callout correctly paraphrases the formulas, omits that condition (ohmic). The bridge is fine.",
                     "Cards are correct. Wrong tense in example 2. Bridge text mentions next block."
                 })
        {
            var claim = AcademicAutoValidator.Apply(baseLesson, rawClaim, blk,
                new("partial", "SOURCE_DERIVED", dirtyRat, [new(srcItem.ItemId, 1, srcItem.RawText)]), "model-x");
            var l = baseLesson with { ClaimEvidence = [claim] };
            var elig = AcademicAutoValidator.EvaluateRepairEligibility([l], l, blk, claim, allowPriorCandidateRetry: false);
            Assert.NotEqual("BRIDGE_ONLY", elig.Category);
        }
    }

    [Fact]
    public async Task PhaseE_completion_source_exact_corrective_prompt_warns_against_question_level_provenance()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('d', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [
                new SourceExtractedLine(1, "Bài tập V1: Thời điểm nào?"),
                new SourceExtractedLine(1, "V1: Buổi sáng.")
            ],
            1, hash, sourceId.ToString("D"), "bk_se");
        var srcItem = manifest.Items[0];
        var quizBlk = new LessonBlock("blk_q1", "quiz", "ready", "Quiz",
            JsonSerializer.SerializeToElement(new
            {
                questions = new[]
                {
                    new
                    {
                        question_id = "q1",
                        question = "Bài tập V1: Thời điểm nào?",
                        question_type = "written",
                        options = new { },
                        correct_answer = "V1: Buổi sáng.",
                        explanation = "V1: Buổi sáng.",
                        provenance = new { origin = "SOURCE_EXACT" }
                    }
                },
                bridge_text = "Kiểm tra lại hiểu bài."
            }), [], "Bài tập V1: Thời điểm nào?\nV1: Buổi sáng.\nV1: Buổi sáng.", null, null, null);
        var lesson = new BlueprintLesson(Guid.NewGuid(), "Ngữ văn 9", "Đọc hiểu", "Skill", "Obj", [], "C1", "L1", "Body", false,
            sourceId, "lit.pdf", hash, "bk_se", "pg_se", "p1")
        {
            SchemaVersion = 1,
            Blocks = [quizBlk],
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var captured = new List<string>();
        var handler = new SourceExactTwiceHandler(srcItem.ItemId, captured);
        var validator = new AcademicAutoValidator(new LocalHttpFactory(handler),
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "model-x", UseResponsesApi = false });
        var res = await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false, claimOnly: true);

        Assert.Equal(2, captured.Count);
        Assert.Contains("payload.questions[].provenance.origin", captured[0], StringComparison.Ordinal);
        Assert.Contains("payload.questions[].provenance.origin", captured[1], StringComparison.Ordinal);
        Assert.Contains("SOURCE_EXACT yêu cầu toàn bộ claim nguyên văn.", string.Join(" ", res[0].AutomaticValidationDiagnostics), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PhaseE_tech_claim_only_preserves_prior_candidate_rejection_diagnostics()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('e', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [new SourceExtractedLine(1, "Source chemistry fact: 2Mg + O2 -> 2MgO.")],
            1, hash, sourceId.ToString("D"), "bk_co");
        var srcItem = manifest.Items[0];
        var blk = new LessonBlock("blk_fig", "figure", "ready", "Diagram",
            JsonSerializer.SerializeToElement(new { description = "Reaction diagram" }), [], "Reaction diagram", null, null, null);
        var rejDiag = "blk_fig: figure candidate rejected because Mermaid failed syntax/academic logic checks or content preservation; original block remains authoritative [op=22222222-2222-2222-2222-222222222222; stage=figure_candidate_safety; classification=preservation_rejected]";
        var lesson = new BlueprintLesson(Guid.NewGuid(), "Hóa học 9", "Bảo toàn khối lượng", "Skill", "Obj", [], "C1", "L1", "Reaction diagram", false,
            sourceId, "chem.pdf", hash, "bk_co", "pg_co", "p1")
        {
            SchemaVersion = 1,
            Blocks = [blk],
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash,
            AutomaticValidationDiagnostics = [rejDiag]
        };
        var validator = new AcademicAutoValidator(
            new LocalHttpFactory(new SiblingVerdictHandler(srcItem.ItemId)),
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "model-x", UseResponsesApi = false });
        var result = await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false, claimOnly: true);

        Assert.Contains(result[0].AutomaticValidationDiagnostics, d => d.Contains("op=22222222-2222-2222-2222-222222222222", StringComparison.Ordinal));
    }

    private sealed class PhaseDNoopRecoveryStub : IAcademicContentGenerationPort
    {
        public Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false) => throw new NotSupportedException();
        public Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class LocalHttpFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class SiblingVerdictHandler(string itemId) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var verdict = JsonSerializer.Serialize(new
            {
                outcome = "supported",
                origin = "SOURCE_PARAPHRASED",
                rationale = "Verified.",
                evidence = new[] { new { itemId, pdfPage = 1 } }
            });
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = verdict } } } }),
                    System.Text.Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class SourceExactTwiceHandler(string itemId, List<string> captured) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Content is not null)
                captured.Add(await request.Content.ReadAsStringAsync(ct));
            var verdict = JsonSerializer.Serialize(new
            {
                outcome = "supported",
                origin = "SOURCE_EXACT",
                rationale = "Composite quiz.",
                evidence = new[] { new { itemId, pdfPage = 1 } }
            });
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = verdict } } } }),
                    System.Text.Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class SqlServerCrudFactAttribute : FactAttribute
    {
        public SqlServerCrudFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("TPAI_RUN_SQLSERVER_CRUD") != "1" ||
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING")))
                Skip = "SQL Server CRUD test requires TPAI_RUN_SQLSERVER_CRUD=1 and a disposable LocalDB connection string.";
        }
    }
}
