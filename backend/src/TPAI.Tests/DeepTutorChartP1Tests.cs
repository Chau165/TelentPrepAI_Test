using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class DeepTutorChartP1Tests
{
    public sealed record FixtureCheckPoint(double X, double Y);
    public sealed record FixtureQuadratic(double A, double B, double C, double[] Vertex, bool OpensUp, FixtureCheckPoint[] CheckPoints);
    public sealed record ChartParityFixture(
        string Id,
        string Name,
        string Category,
        string Provenance,
        string Justification,
        string ExpectedOutcome,
        string ExpectedQualityCode,
        bool ExpectedRenderLimitation,
        string? ExpectedSemanticMode,
        string? ExpectedXAxisMode,
        FixtureQuadratic? ExpectedQuadratic,
        string RawJson);

    private sealed record FixtureManifest(string SchemaVersion, string BaselineSha, ChartParityFixture[] Fixtures);

    private static string FindFixturesPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "testing", "fixtures", "deeptutor-charts", "parity-fixtures.json");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException("Could not locate docs/testing/fixtures/deeptutor-charts/parity-fixtures.json from " + AppContext.BaseDirectory);
    }

    public static IEnumerable<object[]> ParityFixtureData()
    {
        var json = File.ReadAllText(FindFixturesPath());
        var manifest = JsonSerializer.Deserialize<FixtureManifest>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        foreach (var fixture in manifest.Fixtures)
            yield return [fixture.Id, fixture.ExpectedOutcome, fixture.ExpectedQualityCode, fixture.ExpectedRenderLimitation, fixture.RawJson];
    }

    private static BlueprintLesson BuildLessonWithChart(string rawJson)
    {
        var prose = string.Join(" ", Enumerable.Repeat("Xác định đỉnh, trục đối xứng và chiều mở của parabol.", 5));
        var textBlock = new LessonBlock(
            "text-1", "text", "ready", "Nội dung",
            JsonSerializer.SerializeToElement(new { body = prose }),
            [JsonSerializer.SerializeToElement(new { snippet = "text-1" })],
            prose, null);
        var figureBlock = new LessonBlock(
            "fig-1", "figure", "ready", "Biểu đồ",
            JsonSerializer.SerializeToElement(new { render_type = "chartjs", code = new { content = rawJson } }),
            [JsonSerializer.SerializeToElement(new { snippet = "fig-1" })],
            "", null);
        var blocks = new[] { textBlock, figureBlock };
        var sourceId = Guid.NewGuid();
        return new BlueprintLesson(
            Guid.NewGuid(), "Đại số", "Hàm số bậc hai", "Vẽ đồ thị hàm số bậc hai",
            "Kiểm chứng tọa độ điểm và đồ thị parabol.", [], "Chương IV",
            "Hàm số bậc hai", LessonBlock.Body(blocks), false, sourceId,
            "math9-synthetic.pdf", "hash-p1", "bk_p1", "pg_p1", "text-1 • fig-1")
        {
            Blocks = blocks,
            SchemaVersion = 1,
            GradeNineMath = true,
            Resolution = new AcademicResolution(Guid.NewGuid(), DateTime.UtcNow, "Đã kiểm tra dữ liệu gốc"),
            TaxonomyStatus = "APPROVED",
            TaxonomyReviewedBy = Guid.NewGuid(),
            TaxonomyReviewedAt = DateTime.UtcNow,
            TaxonomyReviewNote = "Đã xác nhận taxonomy trong fixture kiểm thử biểu đồ.",
            ClaimEvidence =
            [
                new BlueprintClaimEvidence("text-1", prose, "NOT_RUN", "SUPPORTED", sourceId,
                    "math9-synthetic.pdf", "12", prose, Guid.NewGuid(), DateTime.UtcNow, "Khớp nội dung fixture.").WithException()
            ],
            CitationReviews = blocks.Select(b =>
                new BlueprintCitationEvidence(b.Id, "VERIFIED", "proof", Guid.NewGuid(), DateTime.UtcNow, "ok")).ToArray()
        };
    }

    [Theory]
    [MemberData(nameof(ParityFixtureData))]
    public void ParityFixtures_MatchExpectedQualityClassificationAndGate(
        string id,
        string expectedOutcome,
        string expectedQualityCode,
        bool expectedRenderLimitation,
        string rawJson)
    {
        var lesson = BuildLessonWithChart(rawJson);
        var report = LessonQuality.Review(lesson);
        var figureIssues = report.Issues.Where(i => i.BlockId == "fig-1").ToArray();

        if (expectedOutcome == "VALID_SUPPORTED")
        {
            Assert.DoesNotContain(figureIssues, i => i.Severity == "BLOCKER");
            Assert.Contains(figureIssues, i => i.Code == "VISUAL" && i.Severity == "REVIEW");
            if (expectedRenderLimitation)
                Assert.Contains(figureIssues, i => i.Code == "CHART_RENDER_LIMIT" && i.Severity == "REVIEW");
            else
                Assert.DoesNotContain(figureIssues, i => i.Code == "CHART_RENDER_LIMIT");

            // Resolution is set, so academic review gate should allow this reviewed lesson.
            LessonQuality.RequireReview(lesson);
        }
        else
        {
            Assert.True(
                figureIssues.Any(i => i.Code == expectedQualityCode && i.Severity == "BLOCKER"),
                $"Fixture {id} expected BLOCKER issue '{expectedQualityCode}', got: " +
                string.Join(", ", figureIssues.Select(i => $"{i.Code}:{i.Severity}({i.Evidence})")));
            Assert.Equal("BLOCKED", report.State);
            Assert.Throws<AcademicValidationException>(() => LessonQuality.RequireReview(lesson));
        }
    }

    [Fact]
    public void LegacyPublicationGate_BlocksContradictoryQuadraticChart_AndAcceptsUpstreamOptionsChart()
    {
        var manifest = JsonSerializer.Deserialize<FixtureManifest>(
            File.ReadAllText(FindFixturesPath()),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var contradictory = manifest.Fixtures.Single(f => f.Id == "DT-CHART-016").RawJson;
        var validUpstream = manifest.Fixtures.Single(f => f.Id == "DT-CHART-002").RawJson;
        var prose = new string('a', 180);

        string BuildLegacyDraft(string chartJson) => JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            body = prose,
            blocks = new object[]
            {
                new { id = "t1", type = "text", status = "ready", payload = new { body = prose } },
                new { id = "f1", type = "figure", status = "ready", payload = new { render_type = "chartjs", code = new { content = chartJson } } }
            }
        });

        Assert.Throws<AcademicValidationException>(() => LessonQuality.ValidateLegacy(BuildLegacyDraft(contradictory)));
        LessonQuality.ValidateLegacy(BuildLegacyDraft(validUpstream));
    }

    [Fact]
    public void ValidChartStillRequiresHumanVisualReviewBeforeApproval()
    {
        var manifest = JsonSerializer.Deserialize<FixtureManifest>(
            File.ReadAllText(FindFixturesPath()),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var validQuadratic = manifest.Fixtures.Single(f => f.Id == "DT-CHART-010").RawJson;
        var unreviewed = BuildLessonWithChart(validQuadratic) with { Resolution = null };

        var report = LessonQuality.Review(unreviewed);
        Assert.Equal("NEEDS_REVIEW", report.State);
        Assert.Contains(report.Issues, i => i.BlockId == "fig-1" && i.Code == "VISUAL" && i.Severity == "REVIEW");
        Assert.Throws<AcademicValidationException>(() => LessonQuality.RequireReview(unreviewed));
    }

    [Fact]
    public void ChartNormalizer_VerifiesQuadraticMetadataAndRejectsDuplicateKeysAndAxisClipping()
    {
        var manifest = JsonSerializer.Deserialize<FixtureManifest>(
            File.ReadAllText(FindFixturesPath()),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        foreach (var fixture in manifest.Fixtures)
        {
            var res = ChartNormalizer.Normalize(fixture.RawJson);
            Assert.Equal(fixture.ExpectedOutcome, res.Outcome);
            Assert.Equal(fixture.ExpectedQualityCode, res.QualityCode);
            if (fixture.ExpectedOutcome == ChartNormalizer.OutcomeValidSupported)
            {
                Assert.NotNull(res.Chart);
                Assert.Equal(fixture.ExpectedSemanticMode, res.Chart!.SemanticMode);
                Assert.Equal(fixture.ExpectedXAxisMode, res.Chart.XAxisMode);
                if (fixture.ExpectedQuadratic is not null)
                {
                    var q = Assert.IsType<QuadraticSpec>(res.Chart.Series[0].Quadratic);
                    Assert.Equal(fixture.ExpectedQuadratic.A, q.A, 6);
                    Assert.Equal(fixture.ExpectedQuadratic.B, q.B, 6);
                    Assert.Equal(fixture.ExpectedQuadratic.C, q.C, 6);
                    Assert.Equal(fixture.ExpectedQuadratic.Vertex[0], q.VertexX, 6);
                    Assert.Equal(fixture.ExpectedQuadratic.Vertex[1], q.VertexY, 6);
                    Assert.Equal(fixture.ExpectedQuadratic.OpensUp, q.OpensUp);
                    foreach (var cp in fixture.ExpectedQuadratic.CheckPoints)
                        Assert.Equal(cp.Y, ChartNormalizer.EvaluateQuadratic(q.A, q.B, q.C, cp.X), 6);
                }
            }
        }

        var dup = ChartNormalizer.Normalize("""{"type":"line","type":"bar","data":{"labels":[1],"datasets":[{"data":[1]}]}}""");
        Assert.Equal(ChartNormalizer.OutcomeMalformedOrUnsafe, dup.Outcome);
        Assert.Equal("CHART_DUPLICATE_KEY", dup.ErrorCode);

        var clipped = ChartNormalizer.Normalize("""{"type":"line","data":{"datasets":[{"label":"S","data":[{"x":-2,"y":4},{"x":2,"y":4}]}]},"options":{"scales":{"x":{"min":0,"max":2}}}}""");
        Assert.Equal(ChartNormalizer.OutcomeSemanticallyInconsistent, clipped.Outcome);
        Assert.Equal("CHART_AXIS_CLIPS_DATA", clipped.ErrorCode);
    }

    [Fact]
    public void BlueprintMerge_SupportsValidatedVersionedFigureCorrection_PreservesProvenanceAndInvalidatesReview()
    {
        var manifest = JsonSerializer.Deserialize<FixtureManifest>(
            File.ReadAllText(FindFixturesPath()),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var brokenJson = manifest.Fixtures.Single(f => f.Id == "DT-CHART-016").RawJson;
        var fixedJson = manifest.Fixtures.Single(f => f.Id == "DT-CHART-010").RawJson;
        var unsafeJson = manifest.Fixtures.Single(f => f.Id == "DT-CHART-034").RawJson;

        var original = BuildLessonWithChart(brokenJson);
        Assert.Equal("BLOCKED", LessonQuality.Review(original).State);

        // Reject unsafe or still-contradictory manual figure edits.
        var badEdit = original with
        {
            Blocks = [original.Blocks[0], original.Blocks[1] with { EditedFigureContent = unsafeJson }]
        };
        Assert.Throws<AcademicValidationException>(() => BlueprintBook.Merge([original], [badEdit]));

        // Accept strictly validated chartjs correction while preserving original Payload and resetting reviews.
        var goodEdit = original with
        {
            Blocks = [original.Blocks[0], original.Blocks[1] with { EditedFigureContent = fixedJson }]
        };
        var merged = BlueprintBook.Merge([original], [goodEdit]).Single();

        Assert.Null(merged.Resolution);
        Assert.True(merged.CitationReviewRequired);
        Assert.Equal("VERIFIED", merged.CitationReviews![0].Status); // Independent text block citation preserved
        Assert.Equal("UNVERIFIED", merged.CitationReviews[1].Status); // Figure block citation invalidated
        Assert.Equal(brokenJson, merged.Blocks[1].Payload.GetProperty("code").GetProperty("content").GetString());
        Assert.Equal(fixedJson, merged.Blocks[1].EditedFigureContent);
        Assert.Equal("NEEDS_REVIEW", merged.Quality!.State);
        Assert.DoesNotContain(merged.Quality.Issues, i => i.Severity == "BLOCKER");

        // Verify BlueprintHistory round-trip preserves both original Payload and EditedFigureContent.
        var revisions = new[] { new BlueprintRevision("v1", [original]), new BlueprintRevision("v2", [merged]) };
        var packed = BlueprintHistory.Write(revisions);
        var unpacked = BlueprintHistory.Read(packed, 2);
        Assert.Equal(brokenJson, unpacked[1].Lessons[0].Blocks[1].Payload.GetProperty("code").GetProperty("content").GetString());
        Assert.Equal(fixedJson, unpacked[1].Lessons[0].Blocks[1].EditedFigureContent);
    }
}
