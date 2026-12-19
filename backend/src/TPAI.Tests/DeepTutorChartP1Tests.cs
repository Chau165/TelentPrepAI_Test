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
        return new BlueprintLesson(
            Guid.NewGuid(), "Đại số", "Hàm số bậc hai", "Vẽ đồ thị hàm số bậc hai",
            "Kiểm chứng tọa độ điểm và đồ thị parabol.", [], "Chương IV",
            "Hàm số bậc hai", LessonBlock.Body(blocks), false, Guid.NewGuid(),
            "math9-synthetic.pdf", "hash-p1", "bk_p1", "pg_p1", "text-1 • fig-1")
        {
            Blocks = blocks,
            SchemaVersion = 1,
            GradeNineMath = true,
            Resolution = new AcademicResolution(Guid.NewGuid(), DateTime.UtcNow, "Đã kiểm tra dữ liệu gốc"),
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
}
