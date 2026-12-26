using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public class LessonQualityTests
{
    [Theory]
    [InlineData("(5-1)/2=2, (5+1)/2=3")]
    [InlineData("- 2×60+3×30=210\n- 3×60+2×30=240")]
    [InlineData("* 2×60+3×30=210")]
    [InlineData(@"\frac{5-1}{2}=2,\qquad x₂=\frac{5+1}{2}=3")]
    [InlineData("2×60+3×30=210, 3×60+2×30=240.")]
    [InlineData("−1,5×2=-3=-6/2")]
    [InlineData(@"0,5\times2^2=2")]
    [InlineData("2(-2)² = 2 × 4 = 8")]
    [InlineData("(5 - 1) / 2 = 2")]
    [InlineData("(5 + 1) / 2 = 3")]
    public void Complete_numeric_equalities_are_preserved(string input) =>
        Assert.DoesNotContain(LessonQuality.Check(input, [], true).Issues, i => i.Code.StartsWith("ARITHMETIC"));

    [Theory]
    [InlineData("5-12=2")]
    [InlineData("2×60+3×30=21")]
    [InlineData("2×60+3×30=210, 3×60+2×30=241")]
    [InlineData(@"\frac{5-1}{2}=3")]
    [InlineData("−1,5×2=-3=3")]
    [InlineData("2(-2)² = 6")]
    public void Wrong_numeric_equalities_block_quiz(string input)
    {
        var quiz = Row().Blocks[0] with { Type = "quiz", Text = input };
        Assert.Contains(LessonQuality.Check("", [quiz], true).Issues, i => i.Code == "ARITHMETIC" && i.Severity == "BLOCKER");
    }

    [Theory]
    [InlineData("1/0=0")]
    [InlineData("2+?=4")]
    public void Unsupported_arithmetic_requires_review(string input) =>
        Assert.Contains(LessonQuality.Check(input, [], true).Issues, i => i.Code == "ARITHMETIC_UNVERIFIED" && i.Severity == "REVIEW");

    [Fact]
    public void Skill_that_duplicates_its_only_objective_requires_academic_review()
    {
        var skill = "Identify the main claim";
        var row = Row() with
        {
            GradeNineMath = false,
            SkillProposals = [new BlueprintSkillProposal(skill, [skill])],
            Resolution = new(Guid.Parse("b11b8a4a-d3ab-4e63-bb3a-67ab987c1122"), DateTime.UtcNow, "Đã xem xét.")
        };

        var report = LessonQuality.Review(row);

        Assert.Equal("BLOCKED", report.State);
        Assert.Contains(report.Issues, issue => issue.Code == "SKILL_OBJECTIVE_CONFLATION" && issue.Severity == "BLOCKER");
        Assert.Throws<AcademicValidationException>(() => LessonQuality.RequireReview(row));
    }

    [Fact]
    public void Distinct_skill_and_objective_do_not_trigger_conflation_review()
    {
        var row = Row() with
        {
            GradeNineMath = false,
            SkillProposals = [new BlueprintSkillProposal("Parabola features", ["Identify the vertex and axis of symmetry"])],
            Resolution = null
        };

        var report = LessonQuality.Review(row);

        Assert.DoesNotContain(report.Issues, issue => issue.Code == "SKILL_OBJECTIVE_CONFLATION");
    }

    [Fact]
    public void Unresolved_taxonomy_cannot_be_approved_from_a_native_objective_only_proposal()
    {
        var row = Row() with
        {
            Domain = "",
            Topic = "",
            Skill = "",
            SkillProposals = [],
            TaxonomyStatus = "UNRESOLVED",
            Resolution = new(Guid.Parse("b11b8a4a-d3ab-4e63-bb3a-67ab987c1122"), DateTime.UtcNow, "Đã rà soát.")
        };

        var report = LessonQuality.Review(row);

        Assert.Equal("BLOCKED", report.State);
        Assert.Contains(report.Issues, issue => issue.Code == "TAXONOMY_UNRESOLVED" && issue.Severity == "BLOCKER");
        Assert.Throws<AcademicValidationException>(() => LessonQuality.RequireReview(row));
    }

    [Fact]
    public void Legacy_taxonomy_stays_reviewable_but_requires_an_audited_manager_decision()
    {
        var legacy = Row() with
        {
            TaxonomyStatus = "LEGACY_REVIEW",
            TaxonomyReviewedBy = null,
            TaxonomyReviewedAt = null,
            TaxonomyReviewNote = null,
            Resolution = null
        };

        Assert.Equal("NEEDS_REVIEW", LessonQuality.Review(legacy).State);
        Assert.Throws<AcademicValidationException>(() => LessonQuality.RequireReview(legacy));

        var manager = Guid.NewGuid();
        var reviewed = BlueprintBook.Merge([legacy], [legacy with { ReviewNote = "Đã rà soát taxonomy." }], manager).Single();
        Assert.Equal(manager, reviewed.Resolution!.Reviewer);
        LessonQuality.RequireReview(reviewed);
    }

    [Fact]
    public void New_taxonomy_proposals_require_the_explicit_taxonomy_review_path()
    {
        var row = Row() with { TaxonomyStatus = "PROPOSED", Resolution = new(Guid.NewGuid(), DateTime.UtcNow, "Đã xem.") };

        Assert.Equal("BLOCKED", LessonQuality.Review(row).State);
        Assert.Contains(LessonQuality.Review(row).Issues,
            issue => issue.Code == "TAXONOMY_UNRESOLVED" && issue.Severity == "BLOCKER");
        Assert.Throws<AcademicValidationException>(() => LessonQuality.RequireReview(row));
    }

    [Fact]
    public void Unreviewed_skill_prerequisites_block_blueprint_approval()
    {
        var prerequisiteId = Guid.NewGuid();
        var row = Row() with
        {
            Requires = [prerequisiteId],
            SkillPrerequisiteProposals = [new("Xác định chiều mở", prerequisiteId, "Năng lực tiên quyết", "Nguồn nêu quan hệ.")],
            Resolution = new(Guid.NewGuid(), DateTime.UtcNow, "Đã xem xét.")
        };

        var report = LessonQuality.Review(row);

        Assert.Equal("BLOCKED", report.State);
        Assert.Contains(report.Issues, issue => issue.Code == "SKILL_PREREQUISITE_REVIEW" && issue.Severity == "BLOCKER");
        Assert.Throws<AcademicValidationException>(() => LessonQuality.RequireReview(row));
    }

    [Theory]
    [InlineData("figure", "{\"type\":\"line\",\"data\":{\"datasets\":[]}}")]
    [InlineData("interactive", "<script>alert(1)</script>")]
    public void NoArtifactProse(string type, string content)
    {
        var page = JsonSerializer.SerializeToElement(new { blocks = new[] { new {
            id = "b", type, status = "ready", payload = new { render_type = "chartjs", code = new { content } }
        } } });
        var lesson = BookContentExtractor.ExtractLessons(page).Single();
        Assert.DoesNotContain(content, lesson.BodyText);
        Assert.Contains("render_type", JsonSerializer.Serialize(lesson));
        Assert.False(BookContentExtractor.IsSubstantive([lesson]));
    }

    [Theory]
    [InlineData("5x+3y=51; 2x+4y=30. x=9,y=3", "SYSTEM")]
    [InlineData("3x + 2y = 55; 2x + 3y = 45. x = 15, y = 5", null)]
    [InlineData("x² - 5x + 6 = 0 có hai nghiệm 2,3", null)]
    [InlineData("x² - 5x + 6 = 0 có hai nghiệm 1,3", "ROOTS")]
    [InlineData("x² - 5x + 6 = 0 vô nghiệm", "ROOT_COUNT")]
    [InlineData("Δ = b² + 4ac", "DELTA")]
    [InlineData("y = 0.5x². M(2,2) thuộc, N(2,3) không thuộc", null)]
    [InlineData("y=0,5x². N(2;3) thuộc đồ thị", "POINT")]
    [InlineData("y=0.5x². x = [-2,-1,0,1,2], y = [2,0.5,0,0.5,2]", null)]
    [InlineData("y=0.5x². x = [-2,-1,0,1,2], y = [2,0.5,0,0.5,4]", "TABLE")]
    [InlineData("3 × 15 + 2 × 5 = 54", "ARITHMETIC")]
    [InlineData(@"Ta có $\frac{2}{3$", "LATEX")]
    [InlineData("This is the solution of the equation.", "LANGUAGE")]
    [InlineData("Theo PDF trang 99", "PAGE_UNVERIFIED")]
    public void GradeNine(string prose, string? code)
    {
        var report = LessonQuality.Check(prose, [], true);
        if (code == null) Assert.DoesNotContain(report.Issues, i => i.Severity == "BLOCKER");
        else Assert.Contains(report.Issues, i => i.Code == code);
        if (code == "SYSTEM") Assert.Equal("BLOCKED", report.State);
    }

    [Fact]
    public void Audit()
    {
        var page = JsonSerializer.SerializeToElement(new { blocks = new object[] {
            new { id = "a", type = "text", payload = new { body = "Đây là phát biểu khác với nguồn." },
                source_anchors = new[] { new { kind = "kb", kb_name = "wrong", snippet = "Nội dung trích từ sách", @ref = "doc" } } },
            new { id = "b", type = "unknown", payload = new { html = "<script/>" } }
        } });
        var blocks = BookContentExtractor.ExtractLessons(page).Single().Blocks;
        var report = LessonQuality.Check("", blocks, true, "kb", ["Chỉ ghi metadata khi tài liệu cung cấp đủ căn cứ"]);
        Assert.Contains(report.Issues, i => i.Code == "SKILL");
        Assert.Contains(report.Issues, i => i.Code == "KB" && i.BlockId == "a");
        Assert.Contains(report.Issues, i => i.Code == "UNKNOWN" && i.BlockId == "b");
        Assert.Contains(report.Issues, i => i.Code == "NO_EVIDENCE");
        Assert.Equal("doc", blocks[0].SourceAnchors[0].GetProperty("ref").GetString());
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""[{"ref":"other"}]""")]
    [InlineData("""[{"snippet":"a"},{"ref":"b"}]""")]
    public void AmbiguousEditRequiresFreshReview(string anchors)
    {
        var original = Row();
        var first = original.Blocks[0] with { SourceAnchors = JsonSerializer.Deserialize<JsonElement[]>(anchors)! };
        var row = original with { Blocks=[first,original.Blocks[1]], Resolution=new(Guid.NewGuid(),DateTime.UtcNow,"ok"),
            CitationReviews=[original.CitationReviews![0], original.CitationReviews[1] with { Status="ACCEPTED_UNRESOLVED" }] };
        var edit = row with { Blocks=[first with { EditedText="Nội dung mới" },row.Blocks[1]] };
        var saved = BlueprintBook.Merge([row],[edit]).Single();
        Assert.Null(saved.Resolution);
        Assert.NotNull(saved.Quality);
        Assert.All(saved.CitationReviews!, c => {
            Assert.Equal("UNVERIFIED",c.Status);
            Assert.Null(c.ReviewedAt);
            Assert.Null(c.Evidence);
            Assert.Null(c.ReviewedBy);
            Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateCitation(c));
        });
        Assert.Equal("VERIFIED",row.CitationReviews![0].Status);
    }

    [Theory]
    [InlineData(true, """{"type":"line","data":{"datasets":[{"label":"y=x²","data":[{"x":-2,"y":4},{"x":0,"y":0},{"x":2,"y":4}]}]}}""")]
    [InlineData(true, """{"type":"scatter","data":{"datasets":[{"data":[{"x":3,"y":-1},{"x":-2,"y":4}]},{"data":[{"x":0,"y":1}]}]}}""")]
    [InlineData(true, """{"type":"bar","data":{"labels":["a","b"],"datasets":[{"data":[-1,3]}]}}""")]
    [InlineData(false, """{"type":"line","data":{"datasets":[{"data":[]}]}}""")]
    [InlineData(false, """{"type":"bar","data":{"datasets":[{"data":[{"x":1,"y":1}]}]}}""")]
    [InlineData(false, """{"type":"line","data":{"datasets":[{"data":[{"x":1,"y":1},2]}]}}""")]
    [InlineData(false, """{"type":"line","data":{"datasets":[{"data":[{"x":1e999,"y":1}]}]}}""")]
    [InlineData(false, """{"type":"line","data":{"datasets":[{"data":[{"x":1,"y":1,"__proto__":{}}]}]}}""")]
    [InlineData(false, """{"type":"line","data":{"labels":["<script>"],"datasets":[{"data":[0]}]}}""")]
    [InlineData(true, """{"type":"line","options":{"plugins":{}},"data":{"labels":[1],"datasets":[{"data":[0]}]}}""")]
    [InlineData(false, """{"type":"line","options":{"plugins":{"annotation":{}}},"data":{"labels":[1],"datasets":[{"data":[0]}]}}""")]
    [InlineData(false, """{"type":"line","data":{"labels":[1],"datasets":[{"label":"javascript:alert(1)","data":[1]}]}}""")]
    [InlineData(false, """{"type":"line","data":{"datasets":[null]}}""")]
    [InlineData(false, """{"type":"line","data":{"datasets":[{"data":[{"x":"1","y":0}]}]}}""")]
    [InlineData(false, """{"type":"line","data":{"datasets":[{"data":[{"x":1,"y":NaN}]}]}}""")]
    [InlineData(false, """{""")]
    public void ChartContract(bool supported, string content)
    {
        var row = Row();
        var figure = row.Blocks[0] with { Type="figure", Payload=JsonSerializer.SerializeToElement(new {
            render_type="chartjs", code=new { content } }) };
        var lesson = row with { Blocks=[figure,row.Blocks[1]], Resolution=new(Guid.NewGuid(),DateTime.UtcNow,"checked") };
        var issues = LessonQuality.Review(lesson).Issues;
        var hasChartBlocker = issues.Any(i => i.Code is "CHART" or "CHART_UNSAFE" or "CHART_UNSUPPORTED" or "CHART_MATH_MISMATCH" && i.Severity == "BLOCKER");
        Assert.Equal(!supported, hasChartBlocker);
        if (supported) LessonQuality.RequireReview(lesson);
        else Assert.Throws<AcademicValidationException>(() => LessonQuality.RequireReview(lesson));
    }

    static BlueprintLesson Row()
    {
        var text = string.Join(" ", Enumerable.Repeat("Xác định chiều mở của parabol.", 6));
        var blocks = new[] { "a", "b" }.Select(id => new LessonBlock(id, "text", "ready", "",
            JsonSerializer.SerializeToElement(new { body = text }), [JsonSerializer.SerializeToElement(new { snippet = id })], text, null)).ToArray();
        var sourceId = Guid.NewGuid();
        return new BlueprintLesson(Guid.NewGuid(), "Đại số","Hàm số","Xác định chiều mở","Mục tiêu",[],
            "I","Đồ thị",LessonBlock.Body(blocks),false,sourceId,"file.pdf","hash","book","pg","a • b")
        {
            Blocks = blocks, SchemaVersion = 1, GradeNineMath = true,
            TaxonomyStatus = "APPROVED", TaxonomyReviewedBy = Guid.NewGuid(),
            TaxonomyReviewedAt = DateTime.UtcNow, TaxonomyReviewNote = "Đã xác nhận taxonomy.",
            ClaimEvidence = blocks.Select(block => new BlueprintClaimEvidence(block.Id, block.Text, "NOT_RUN", "SUPPORTED",
                sourceId, "Sách giáo khoa", "Trang 12", block.Text, Guid.NewGuid(), DateTime.UtcNow, "Đã đối chiếu.").WithException()).ToArray(),
            CitationReviews = blocks.Select(b => new BlueprintCitationEvidence(b.Id,"VERIFIED","proof",Guid.NewGuid(),DateTime.UtcNow,"ok")).ToArray()
        };
    }

    [Fact]
    public void BlockEditAndReview()
    {
        var row = Row();
        var edit = row with { Blocks = [row.Blocks[0] with { EditedText = "5x+3y=51; 2x+4y=30. x=9,y=3" },row.Blocks[1]] };
        var saved = BlueprintBook.Merge([row],[edit]).Single();
        Assert.Contains("5x+3y", saved.Body);
        Assert.Equal("UNVERIFIED",saved.CitationReviews![0].Status);
        Assert.Equal("VERIFIED",saved.CitationReviews[1].Status);
        Assert.Throws<AcademicValidationException>(() => LessonQuality.RequireReview(saved));
        Assert.Equal(row.Body, BlueprintBook.Merge([row with { Locked = true }],[edit]).Single().Body);
    }

    [Fact]
    public void PdfTargets()
    {
        var path = Environment.GetEnvironmentVariable("TPAI_QUALITY_PDF");
        var pdf = path == null ? new SourceCoverage(["","","","","","Bài A — Hàm số\nBài B — Phương trình\nBài C — Giá vé"])
            : SourceCoverage.Read(path,default);
        var matrix = SourceCoverage.Evaluate(pdf.Targets(), [Row()]);
        foreach (var name in new[] { "Bài A", "Bài B", "Bài C" })
            Assert.Contains(matrix, i => i.PdfPage == 6 && i.Label.StartsWith(name) && i.State == "NEEDS_REVIEW" && i.TextMatch == "NONE");
    }

    [Fact]
    public void HistoryRoundtrip()
    {
        var original = Row();
        var revised = original with { Title = "Đồ thị mới" };
        var revisions = new[] { new BlueprintRevision("1",[original]), new BlueprintRevision("2",[revised]) };
        var packed = BlueprintHistory.Write(revisions);
        Assert.Contains("SnapshotIndex", packed);
        var unpacked = BlueprintHistory.Read(packed);
        Assert.Equal(JsonSerializer.Serialize(revisions),JsonSerializer.Serialize(unpacked));
        Assert.Equal(2, BlueprintHistory.Read(JsonSerializer.Serialize(revisions)).Length);
    }

    [Theory]
    [InlineData("partial")]
    [InlineData("error")]
    public void RejectPartial(string state)
    {
        var page = JsonSerializer.SerializeToElement(new { status = state, blocks = new[] {
            new { id="a", type="section", status="ready", payload=new { intro=new string('x',350) } } } });
        Assert.False(BookContentExtractor.IsSubstantive(BookContentExtractor.ExtractLessons(page)));
    }

    [Fact]
    public void ReviewRequiresActorAndSeparateCitationAudit()
    {
        var row = Row();
        var actor = Guid.NewGuid();
        Assert.Throws<AcademicValidationException>(() => LessonQuality.RequireReview(row));
        var updated = BlueprintBook.Merge([row],[row with { ReviewNote = "Đã kiểm tra bản gốc." }],actor).Single();
        Assert.Equal(actor, updated.Resolution!.Reviewer);
        LessonQuality.RequireReview(updated);
        Assert.Equal(row.CitationReviews,updated.CitationReviews);
        Assert.Null(BlueprintBook.Merge([updated],[updated with { Title = "Bài mới" }]).Single().Resolution);
        Assert.Throws<AcademicValidationException>(() => LessonQuality.ValidateLegacy("""{"body":"5x+3y=51; 2x+4y=30; x=9,y=3"}"""));
    }

    [Fact]
    public void GroundingAndEnrichment()
    {
        var row = Row();
        var b = row.Blocks[0] with { SourceAnchors = [JsonSerializer.SerializeToElement(new { kind = "kb",kb_name="k",snippet=row.Blocks[0].Text })] };
        var matches = new SourceCoverage(["",b.Text]).Match([b],"k");
        Assert.Equal(2,Assert.Single(matches).PdfPage);
        Assert.Empty(new SourceCoverage([b.Text,b.Text]).Match([b],"k"));
        Assert.Empty(new SourceCoverage(["khác"]).Match([b],"k"));
        Assert.Equal("SOURCE_DERIVED",LessonQuality.Check(b.Text,[b],true,"k",[],matches).Claims.Single().Origin);
        Assert.Equal("AI_ENRICHMENT",LessonQuality.Check("",[b with { EditedText = "AI_ENRICHMENT" }],true,"k",[],matches).Claims.Single().Origin);
    }

    [Theory]
    [InlineData("chartjs", "{}", "CHART")]
    [InlineData("svg", "<svg onload='alert(1)'/>", "UNSAFE_FIGURE")]
    [InlineData("mermaid", "graph TD; A-->B", "VISUAL")]
    public void FigurePolicy(string render_type,string content,string code)
    {
        var b = Row().Blocks[0] with { Type = "figure", Payload = JsonSerializer.SerializeToElement(new { render_type,code=new { content } }) };
        Assert.Contains(LessonQuality.Check("",[b],true).Issues,i => i.Code == code);
    }

    [Theory]
    [InlineData("5x+3y=51; 2x+4y=30 nên x=9, y=3. Đính chính: x=57/7.", "SYSTEM")]
    [InlineData("x² - 5x + 6 = 0 có nghiệm x₁ = 2, x₂ = 4", "ROOTS")]
    [InlineData("x₁+x₂=b/a", "VIETE")]
    [InlineData("Theo Vi-ét: x₁+x₂=-b/a", "VIETE_CONDITIONS")]
    [InlineData("Tính 3 × 2 = 7", "ARITHMETIC")]
    [InlineData("Ta được 15 nghìn đồng = 15 đồng", "UNITS")]
    [InlineData("Đáp án sai, sửa lại kết quả", "CONTRADICTION")]
    public void WorkedSolutions(string claim,string code) =>
        Assert.Contains(LessonQuality.Check(claim, [], true).Issues,i => i.Code == code);

    [Fact]
    public void SnapshotSurvivesPublicationSync()
    {
        var row = Row() with { Resolution = new(Guid.NewGuid(),DateTime.UtcNow,"Đối chiếu trực tiếp") };
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var draft = new TPAI.Module.ExamReadiness.Domain.LessonContent {
            Id = Guid.NewGuid(), CurriculumUnitId = row.Id, SourceMaterialId = row.SourceId,
            Title = row.Title, ContentType = "TEXT", ApprovalStatus = "DRAFT",
            ContentJson = JsonSerializer.Serialize(new { row.Title, row.Body, row.Blocks, row.SourceAnchors,
                row.SchemaVersion, row.Resolution, row.Kb,
                provenance = new { deepTutorBookId = row.Book, pageId = row.Page, sourceId = row.SourceId, sha256 = row.Hash } },web)
        };
        var json = BlueprintApply.SynchronizeLessonCitations(draft,row);
        var saved = JsonDocument.Parse(json).RootElement;
        Assert.Equal(2,saved.GetProperty("blocks").GetArrayLength());
        Assert.Equal("VERIFIED",saved.GetProperty("citations")[0].GetProperty("status").GetString());
        draft.ContentJson = json.Replace("\"id\":\"a\"", "\"id\":\"other\"");
        Assert.Throws<AcademicValidationException>(() => BlueprintApply.SynchronizeLessonCitations(draft,row));
    }

    [Fact]
    public void VietnameseFallbackAndIntentionalEnglish()
    {
        const string fallback = "This section unpacks **Hàm số** in three steps.";
        Assert.Contains(LessonQuality.Check(fallback,[],true).Issues,i => i.Code == "LANGUAGE");
        Assert.DoesNotContain(LessonQuality.Check(fallback,[],false).Issues,i => i.Code == "LANGUAGE");
    }

    [Fact]
    public void LegacyContentCannotBypassBlockPolicy()
    {
        var draft = JsonSerializer.Serialize(new { schemaVersion=1,body=new string('a',200),
            blocks=new[] { new { id="1",type="text",status="ready",payload=new { body=new string('a',200) },
                sourceAnchors=new[] { new { kind="kb",kb_name="wrong" } } } },
            provenance=new { knowledgeBases=new[] { "k" } } });
        Assert.Throws<AcademicValidationException>(() => LessonQuality.ValidateLegacy(draft));
        LessonQuality.ValidateLegacy(draft.Replace("wrong","k"));
        Assert.Throws<AcademicValidationException>(() => LessonQuality.ValidateLegacy(draft.Replace("ready","error")));
        Assert.Throws<AcademicValidationException>(() => LessonQuality.ValidateLegacy("""{"body":"<script>alert(1)</script>"}"""));
    }

    [Fact]
    public void InvalidInputsAndQuiz()
    {
        var b = Row().Blocks[0];
        var quiz = b with { Type="quiz", Payload=JsonSerializer.SerializeToElement(new { questions=new[] { new {
            question="Chọn nghiệm", options=new { A="1",B="2" }, correct_answer="C" } } }) };
        Assert.Contains(LessonQuality.Check("",[quiz],true).Issues,i => i.Code == "QUESTION_ANSWER");
        var chart = b with { Type="figure", Payload=JsonSerializer.SerializeToElement(new { render_type="chartjs",
            code=new { content="""{"type":"line","data":{"labels":[1,2],"datasets":[{"data":[1,4]}]}}""" } }) };
        Assert.Contains(LessonQuality.Check("",[chart],true).Issues,i => i.Code == "VISUAL");
        var malformed = chart with { Payload = JsonSerializer.SerializeToElement(new { render_type="chartjs", code=new { content="{" } }) };
        Assert.Contains(LessonQuality.Check("",[malformed],true).Issues,i => i.Code == "CHART");
        Assert.Contains(LessonQuality.Check("",[b with { Status="error" }],true).Issues,i => i.Code == "FAILED");
        Assert.Contains(LessonQuality.Check("",[b with { Type="interactive" }],true).Issues,i => i.Code == "DISABLED");
        Assert.Contains(LessonQuality.Check("",[b with { Type="code" }],true).Issues,i => i.Code == "CODE");
        Assert.Throws<AcademicValidationException>(() => LessonBlock.Read(JsonSerializer.SerializeToElement(new { blocks=new[] { new { id="a" },new { id="a" } } })));
    }

    [Fact]
    public void MissingHeadingAndCoverageStates()
    {
        var original = Row();
        var match = new CoverageItem(1,"A",original.Blocks[0].Text,"MISSING",[]);
        Assert.Equal("NEEDS_REVIEW",SourceCoverage.Evaluate([match],[original])[0].State);
        Assert.Equal("NEEDS_REVIEW",SourceCoverage.Evaluate([match with { Excerpt = match.Excerpt+" câu hỏi khác" }],[original])[0].State);
        Assert.Equal("NOT_VERIFIABLE",new SourceCoverage([]).Targets()[0].State);
        var header = JsonSerializer.SerializeToElement(new { blocks = new[] { new { type="text",payload=new { body="# "+new string('x',350) } } } });
        Assert.False(BookContentExtractor.IsSubstantive(BookContentExtractor.ExtractLessons(header)));
    }

    [Fact]
    public void Unassessed_coverage_cannot_be_overridden_by_a_generic_review_note()
    {
        var row = Row() with
        {
            Coverage = [new CoverageItem(1, "Phương trình", "Giải phương trình bậc hai", "NEEDS_REVIEW", [])]
        };

        var report = LessonQuality.Review(row);

        Assert.Equal("BLOCKED", report.State);
        Assert.Contains(report.Issues, issue => issue.Code == "COVERAGE_ASSESSMENT" && issue.Severity == "BLOCKER");
    }
}
