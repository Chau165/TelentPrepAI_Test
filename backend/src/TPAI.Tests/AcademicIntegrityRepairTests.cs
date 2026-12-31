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
