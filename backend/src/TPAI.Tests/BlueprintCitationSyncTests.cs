using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Data.Common;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TPAI.Module.CommerceScheduling;
using TPAI.Module.ExamReadiness;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.Learning;
using TPAI.Module.Learning.Domain;
using TPAI.Module.Learning.Infrastructure;
using TPAI.Module.PlatformWorkspaces;
using TPAI.Module.PlatformWorkspaces.Domain;
using TPAI.Module.PlatformWorkspaces.Infrastructure;
using TPAI.SharedKernel.Security;
using Xunit;

namespace TPAI.Tests;

public sealed class BlueprintCitationSyncTests
{
    private static readonly Guid ManagerId = Guid.Parse("b11b8a4a-d3ab-4e63-bb3a-67ab987c1122");
    private static readonly DateTime ReviewedAt = new(2026, 12, 18, 8, 30, 0, DateTimeKind.Utc);
    private const string RecoverySourceText = "Ví dụ: The treaty was signed in 1919. The example preserves the classroom explanation and chronology. " +
        "The example preserves the classroom explanation and chronology. The example preserves the classroom explanation and chronology.";
    private static readonly string RecoveryOriginalText = RecoverySourceText.Replace("1919", "1918", StringComparison.Ordinal);

    private static BlueprintRuleSourceEvidence ValidRuleSource() => new(
        "OFFICIAL_DOCUMENT",
        "SCHOOL",
        2027,
        "Trường THPT Chuyên Test",
        "01",
        "Quyết định 123/QĐ-SGDĐT",
        "https://example.gov.vn/qd-123",
        "VERIFIED",
        ManagerId,
        ReviewedAt,
        "Đã đối chiếu văn bản quy chế chính thức.");

    private static BlueprintLesson CreateLesson(
        Guid? id = null,
        Guid? sourceId = null,
        string title = "Bài 1: Phương trình bậc nhất",
        string citation = "SGK Toán 9, trang 12 • SBT Toán 9, trang 15",
        BlueprintCitationEvidence[]? reviews = null,
        string hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")
    {
        var lessonId = id ?? Guid.NewGuid();
        var materialId = sourceId ?? Guid.NewGuid();
        var body = new string('a', 200);
        return new BlueprintLesson(lessonId, "Đại số", "Phương trình", "Giải phương trình bậc nhất",
            "Giải và biện luận phương trình ax + b = 0", [], "Chương 1", title, body, false, materialId,
            "toan9.txt", hash, "book-1", "page-1", citation)
        {
            CitationReviews = reviews,
            ClaimEvidence = [new BlueprintClaimEvidence("$lesson", body, "NOT_RUN", "SUPPORTED", materialId,
                "Sách Toán 9", "Trang in 12", body, ManagerId, ReviewedAt, "Đã đối chiếu với nguồn." ).WithException()],
            SkillProposals = [new BlueprintSkillProposal("Giải phương trình bậc nhất", ["Giải phương trình ax + b = 0"])]
        };
    }

    private static LessonContent CreateDraftLessonContent(
        BlueprintLesson lesson,
        string? customJsonOverride = null)
    {
        var contentJson = customJsonOverride ?? JsonSerializer.Serialize(new
        {
            title = lesson.Title,
            body = lesson.Body,
            objective = lesson.Objective,
            domain = lesson.Domain,
            topic = lesson.Topic,
            skillProposals = new[]
            {
                new
                {
                    id = Guid.NewGuid(),
                    name = lesson.Skill,
                    objectives = new[] { lesson.Objective }
                }
            },
            citations = new[] { new { value = lesson.Citation, status = "UNVERIFIED" } },
            provenance = new
            {
                deepTutorBookId = lesson.Book,
                pageId = lesson.Page,
                sourceId = lesson.SourceId,
                sha256 = lesson.Hash
            },
            unrelatedTag = new { source = "preserved", version = 42 }
        });

        return new LessonContent
        {
            Id = Guid.NewGuid(),
            CurriculumUnitId = lesson.Id,
            SourceMaterialId = lesson.SourceId,
            Title = lesson.Title,
            ContentType = "TEXT",
            VersionNo = 1,
            ApprovalStatus = "DRAFT",
            CreatedAt = DateTime.UtcNow,
            ContentJson = contentJson
        };
    }

    [Fact]
    public void Verified_citation_synchronizes_evidence_and_review_metadata_while_preserving_lesson_fields()
    {
        var lesson = CreateLesson(
            citation: "SGK Toán 9, trang 12",
            reviews:
            [
                new BlueprintCitationEvidence(
                    "SGK Toán 9, trang 12",
                    "VERIFIED",
                    "https://example.edu.vn/sgk-toan9#page=12",
                    ManagerId,
                    ReviewedAt,
                    "Đã đối chiếu trang 12.")
            ]);
        var draft = CreateDraftLessonContent(lesson);

        var updatedJson = BlueprintApply.SynchronizeLessonCitations(draft, lesson);

        using var doc = JsonDocument.Parse(updatedJson);
        var root = doc.RootElement;
        Assert.Equal(lesson.Title, root.GetProperty("title").GetString());
        Assert.Equal(lesson.Body, root.GetProperty("body").GetString());
        Assert.Equal(lesson.Objective, root.GetProperty("objective").GetString());
        Assert.Equal(lesson.Domain, root.GetProperty("domain").GetString());
        Assert.Equal(lesson.Topic, root.GetProperty("topic").GetString());
        Assert.Single(root.GetProperty("skillProposals").EnumerateArray());
        Assert.Equal("preserved", root.GetProperty("unrelatedTag").GetProperty("source").GetString());
        Assert.Equal(42, root.GetProperty("unrelatedTag").GetProperty("version").GetInt32());

        var provenance = root.GetProperty("provenance");
        Assert.Equal(lesson.Book, provenance.GetProperty("deepTutorBookId").GetString());
        Assert.Equal(lesson.Page, provenance.GetProperty("pageId").GetString());
        Assert.Equal(lesson.SourceId, provenance.GetProperty("sourceId").GetGuid());
        Assert.Equal(lesson.Hash, provenance.GetProperty("sha256").GetString());

        var citations = root.GetProperty("citations").EnumerateArray().ToArray();
        var item = Assert.Single(citations);
        Assert.Equal("SGK Toán 9, trang 12", item.GetProperty("value").GetString());
        Assert.Equal("VERIFIED", item.GetProperty("status").GetString());
        Assert.Equal("https://example.edu.vn/sgk-toan9#page=12", item.GetProperty("evidence").GetString());
        Assert.Equal(ManagerId, item.GetProperty("reviewedBy").GetGuid());
        Assert.Equal(ReviewedAt, item.GetProperty("reviewedAt").GetDateTime().ToUniversalTime());
        Assert.Equal("Đã đối chiếu trang 12.", item.GetProperty("note").GetString());
    }

    [Fact]
    public void Accepted_unresolved_citation_remains_explicitly_unresolved_with_null_evidence()
    {
        var lesson = CreateLesson(
            citation: "Tài liệu tham khảo nội bộ",
            reviews:
            [
                new BlueprintCitationEvidence(
                    "Tài liệu tham khảo nội bộ",
                    "ACCEPTED_UNRESOLVED",
                    null,
                    ManagerId,
                    ReviewedAt,
                    "Không có bản in gốc để đối chiếu, chấp nhận kèm ghi nhận rủi ro.")
            ]);
        var draft = CreateDraftLessonContent(lesson);

        var updatedJson = BlueprintApply.SynchronizeLessonCitations(draft, lesson);

        using var doc = JsonDocument.Parse(updatedJson);
        var item = Assert.Single(doc.RootElement.GetProperty("citations").EnumerateArray());
        Assert.Equal("Tài liệu tham khảo nội bộ", item.GetProperty("value").GetString());
        Assert.Equal("ACCEPTED_UNRESOLVED", item.GetProperty("status").GetString());
        Assert.True(item.TryGetProperty("evidence", out var evidenceElement));
        Assert.Equal(JsonValueKind.Null, evidenceElement.ValueKind);
        Assert.Equal(ManagerId, item.GetProperty("reviewedBy").GetGuid());
        Assert.Equal(ReviewedAt, item.GetProperty("reviewedAt").GetDateTime().ToUniversalTime());
        Assert.Equal("Không có bản in gốc để đối chiếu, chấp nhận kèm ghi nhận rủi ro.", item.GetProperty("note").GetString());
    }

    [Fact]
    public void Multiple_citations_with_different_decisions_in_one_lesson_are_synchronized_individually()
    {
        var lesson = CreateLesson(
            citation: "SGK Toán 9, trang 12 • SBT Toán 9, trang 15",
            reviews:
            [
                new BlueprintCitationEvidence(
                    "SGK Toán 9, trang 12",
                    "VERIFIED",
                    "https://example.edu.vn/sgk#p12",
                    ManagerId,
                    ReviewedAt,
                    "Khớp SGK."),
                new BlueprintCitationEvidence(
                    "SBT Toán 9, trang 15",
                    "ACCEPTED_UNRESOLVED",
                    null,
                    ManagerId,
                    ReviewedAt.AddMinutes(5),
                    "Chưa có bản scan trang 15.")
            ]);
        var draft = CreateDraftLessonContent(lesson);

        var updatedJson = BlueprintApply.SynchronizeLessonCitations(draft, lesson);

        using var doc = JsonDocument.Parse(updatedJson);
        var citations = doc.RootElement.GetProperty("citations").EnumerateArray().ToArray();
        Assert.Equal(2, citations.Length);

        Assert.Equal("SGK Toán 9, trang 12", citations[0].GetProperty("value").GetString());
        Assert.Equal("VERIFIED", citations[0].GetProperty("status").GetString());
        Assert.Equal("https://example.edu.vn/sgk#p12", citations[0].GetProperty("evidence").GetString());
        Assert.Equal("Khớp SGK.", citations[0].GetProperty("note").GetString());

        Assert.Equal("SBT Toán 9, trang 15", citations[1].GetProperty("value").GetString());
        Assert.Equal("ACCEPTED_UNRESOLVED", citations[1].GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, citations[1].GetProperty("evidence").ValueKind);
        Assert.Equal("Chưa có bản scan trang 15.", citations[1].GetProperty("note").GetString());
    }

    [Fact]
    public void Cohort_validation_and_sync_reject_missing_unreviewed_invalid_duplicated_and_mismatched_identity()
    {
        var flowId = Guid.NewGuid();
        var trackId = Guid.NewGuid();
        var schoolId = Guid.NewGuid();
        var curriculumId = Guid.NewGuid();
        var validLesson = CreateLesson(
            citation: "Trang 12",
            reviews: [new BlueprintCitationEvidence("Trang 12", "VERIFIED", "https://example.edu.vn/12", ManagerId, ReviewedAt, "OK")]);

        FlowRow MakeFlow(BlueprintLesson[] lessons) => new(
            flowId, ManagerId, schoolId, trackId, curriculumId, "Toán", 9, 2027, 1,
            JsonSerializer.Serialize(new[] { new BlueprintRevision("v1", lessons) }),
            ReviewedAt, ReviewedAt, null);

        // Missing citations on a second lesson even though first lesson has valid citation.
        var missingCitationLesson = CreateLesson(citation: "   ", reviews: null);
        Assert.Throws<AcademicValidationException>(() => BlueprintApply.ValidateCohortCitations(
            ValidRuleSource(), "Trường THPT Chuyên Test", "01", 2027,
            [(MakeFlow([validLesson, missingCitationLesson]), [validLesson, missingCitationLesson])],
            1, 1));

        // Unreviewed legacy citation.
        var unreviewedLesson = CreateLesson(citation: "Trang 20", reviews: null);
        Assert.Throws<AcademicValidationException>(() => BlueprintApply.ValidateCohortCitations(
            ValidRuleSource(), "Trường THPT Chuyên Test", "01", 2027,
            [(MakeFlow([unreviewedLesson]), [unreviewedLesson])],
            1, 1));

        // Invalid citation (VERIFIED without evidence).
        var invalidLesson = CreateLesson(
            citation: "Trang 21",
            reviews: [new BlueprintCitationEvidence("Trang 21", "VERIFIED", " ", ManagerId, ReviewedAt, "Thiếu bằng chứng")]);
        Assert.Throws<AcademicValidationException>(() => BlueprintApply.ValidateCohortCitations(
            ValidRuleSource(), "Trường THPT Chuyên Test", "01", 2027,
            [(MakeFlow([invalidLesson]), [invalidLesson])],
            1, 1));

        // Duplicated citation text within a single lesson.
        var duplicatedCitationLesson = CreateLesson(
            citation: "Trang 12",
            reviews:
            [
                new BlueprintCitationEvidence("Trang 12", "VERIFIED", "https://example.edu.vn/12", ManagerId, ReviewedAt, "Lần 1"),
                new BlueprintCitationEvidence(" trang 12 ", "ACCEPTED_UNRESOLVED", null, ManagerId, ReviewedAt, "Lần 2")
            ]);
        Assert.Throws<AcademicValidationException>(() => BlueprintApply.ValidateCohortCitations(
            ValidRuleSource(), "Trường THPT Chuyên Test", "01", 2027,
            [(MakeFlow([duplicatedCitationLesson]), [duplicatedCitationLesson])],
            1, 1));

        // Mismatched LessonContent identity / provenance.
        var draft = CreateDraftLessonContent(validLesson);
        Assert.Throws<AcademicValidationException>(() => BlueprintApply.SynchronizeLessonCitations(
            new LessonContent
            {
                Id = draft.Id, CurriculumUnitId = Guid.NewGuid(), SourceMaterialId = draft.SourceMaterialId,
                Title = draft.Title, ContentType = draft.ContentType, VersionNo = 1, ApprovalStatus = "DRAFT",
                CreatedAt = draft.CreatedAt, ContentJson = draft.ContentJson
            },
            validLesson));
        Assert.Throws<AcademicValidationException>(() => BlueprintApply.SynchronizeLessonCitations(
            new LessonContent
            {
                Id = draft.Id, CurriculumUnitId = draft.CurriculumUnitId, SourceMaterialId = Guid.NewGuid(),
                Title = draft.Title, ContentType = draft.ContentType, VersionNo = 1, ApprovalStatus = "DRAFT",
                CreatedAt = draft.CreatedAt, ContentJson = draft.ContentJson
            },
            validLesson));
        Assert.Throws<AcademicValidationException>(() => BlueprintApply.SynchronizeLessonCitations(
            new LessonContent
            {
                Id = draft.Id, CurriculumUnitId = draft.CurriculumUnitId, SourceMaterialId = draft.SourceMaterialId,
                Title = "Tiêu đề khác", ContentType = draft.ContentType, VersionNo = 1, ApprovalStatus = "DRAFT",
                CreatedAt = draft.CreatedAt, ContentJson = draft.ContentJson
            },
            validLesson));
        Assert.Throws<AcademicValidationException>(() => BlueprintApply.SynchronizeLessonCitations(
            CreateDraftLessonContent(validLesson, JsonSerializer.Serialize(new
            {
                title = validLesson.Title,
                body = validLesson.Body,
                provenance = new
                {
                    deepTutorBookId = validLesson.Book,
                    pageId = "wrong-page",
                    sourceId = validLesson.SourceId,
                    sha256 = validLesson.Hash
                }
            })),
            validLesson));
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task SqlServer_Setup_AllowsMissingOfficialRuleReference()
    {
        await using var qa = new SqlBlueprintHarness(GetRequiredLocalDbCrudConnectionString());
        await qa.InitializeAsync();

        var flowId = await qa.CreateMathFlowAsync(reference: "");

        Assert.NotEqual(Guid.Empty, flowId);
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task SqlServer_Publish_SynchronizesMultiSubjectCitations_IsIdempotent_AndPersistsToSql()
    {
        var cs = GetRequiredLocalDbCrudConnectionString();
        await using var harness = new SqlBlueprintHarness(cs);
        await harness.InitializeAsync();

        var mathFlow = await harness.CreateSubjectFlowAsync($"Toán_{harness.Suffix}", [
            ("Chương 1", "Bài Toán 1", "SGK Toán 9, trang 12 • SBT Toán 9, trang 15"),
            ("Chương 1", "Bài Toán 2", "SGK Toán 9, trang 18")
        ]);
        var litFlow = await harness.CreateSubjectFlowAsync($"Văn_{harness.Suffix}", [
            ("Chương 1", "Bài Văn 1", "SGK Ngữ Văn 9, trang 25 • Hướng dẫn đọc, trang 27")
        ]);

        var mathLesson1 = mathFlow.Lessons[0];
        var mathLesson2 = mathFlow.Lessons[1];
        var litLesson1 = litFlow.Lessons[0];

        // Review official rule source, claims, and citations before approval (ACCEPTED_UNRESOLVED is permitted at approve).
        await harness.PostReviewRuleSourceAsync(mathFlow.Id, revision: 1);
        await harness.PostAcceptLessonClaimsAsync(mathFlow.Id, revision: 1, mathFlow.Lessons);
        await harness.PostAcceptLessonClaimsAsync(litFlow.Id, revision: 1, litFlow.Lessons);
        await harness.PostReviewCitationsAsync(mathFlow.Id, revision: 1, [
            new BlueprintFlow.CitationReviewDecision(mathLesson1.Id, "SGK Toán 9, trang 12", "VERIFIED", "https://example.edu.vn/toan9#12", "Khớp trang 12 SGK."),
            new BlueprintFlow.CitationReviewDecision(mathLesson1.Id, "SBT Toán 9, trang 15", "ACCEPTED_UNRESOLVED", null, "Chưa truy xuất được SBT bản in."),
            new BlueprintFlow.CitationReviewDecision(mathLesson2.Id, "SGK Toán 9, trang 18", "VERIFIED", "https://example.edu.vn/toan9#18", "Khớp trang 18 SGK.")
        ]);
        await harness.PostReviewCitationsAsync(litFlow.Id, revision: 1, [
            new BlueprintFlow.CitationReviewDecision(litLesson1.Id, "SGK Ngữ Văn 9, trang 25", "ACCEPTED_UNRESOLVED", null, "Chấp nhận thiếu minh chứng trang 25."),
            new BlueprintFlow.CitationReviewDecision(litLesson1.Id, "Hướng dẫn đọc, trang 27", "VERIFIED", "https://example.edu.vn/van9#27", "Đã đối chiếu tài liệu hướng dẫn.")
        ]);

        await harness.CommitAsync(mathFlow, publish: false);
        await harness.CommitAsync(litFlow, publish: false);

        var draftRows = await harness.ReadLessonRowsDirectFromSqlAsync(harness.AllLessonIds);
        Assert.Equal(3, draftRows.Count);
        Assert.All(draftRows.Values, row => Assert.Equal("DRAFT", row.ApprovalStatus));

        // Publication must reject ACCEPTED_UNRESOLVED citations until verified with evidence.
        var blockedPublish = await harness.Client.PostAsJsonAsync($"/api/academic/flow/{mathFlow.Id}/publish", new { revision = 1, maxScore = 10m });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blockedPublish.StatusCode);

        await harness.PostReviewCitationsAsync(mathFlow.Id, revision: 1, [
            new BlueprintFlow.CitationReviewDecision(mathLesson1.Id, "SGK Toán 9, trang 12", "VERIFIED", "https://example.edu.vn/toan9#12", "Khớp trang 12 SGK."),
            new BlueprintFlow.CitationReviewDecision(mathLesson1.Id, "SBT Toán 9, trang 15", "VERIFIED", "https://example.edu.vn/sbt-toan9#15", "Đã bổ sung bản scan trang 15 SBT."),
            new BlueprintFlow.CitationReviewDecision(mathLesson2.Id, "SGK Toán 9, trang 18", "VERIFIED", "https://example.edu.vn/toan9#18", "Khớp trang 18 SGK.")
        ]);
        await harness.PostReviewCitationsAsync(litFlow.Id, revision: 1, [
            new BlueprintFlow.CitationReviewDecision(litLesson1.Id, "SGK Ngữ Văn 9, trang 25", "VERIFIED", "https://example.edu.vn/van9#25", "Đã bổ sung minh chứng trang 25."),
            new BlueprintFlow.CitationReviewDecision(litLesson1.Id, "Hướng dẫn đọc, trang 27", "VERIFIED", "https://example.edu.vn/van9#27", "Đã đối chiếu tài liệu hướng dẫn.")
        ]);

        // Publish via HTTP endpoint -> executes BlueprintApply.Commit(publish: true) in SQL transaction.
        await harness.PostPublishAsync(mathFlow.Id, revision: 1);

        // Read directly from SQL after publication to verify persisted citation metadata and preserved fields.
        var publishedRows = await harness.ReadLessonRowsDirectFromSqlAsync(harness.AllLessonIds);
        Assert.Equal(3, publishedRows.Count);
        Assert.All(publishedRows.Values, row =>
        {
            Assert.Equal("APPROVED", row.ApprovalStatus);
            Assert.Equal(harness.UserId, row.ApprovedBy);
            Assert.NotNull(row.ApprovedAt);
        });

        AssertMathLesson1(publishedRows[mathLesson1.Id], mathLesson1);
        AssertSingleVerifiedLesson(publishedRows[mathLesson2.Id], mathLesson2, "SGK Toán 9, trang 18", "https://example.edu.vn/toan9#18", "Khớp trang 18 SGK.");
        AssertLitLesson1(publishedRows[litLesson1.Id], litLesson1);

        Assert.NotEqual(mathFlow.ComponentId, litFlow.ComponentId);
        Assert.NotEqual(mathFlow.CurriculumId, litFlow.CurriculumId);
        var stateAfterFirstPublish = await harness.ReadPublicationStateDirectFromSqlAsync([mathFlow.Id, litFlow.Id]);
        Assert.Equal("PUBLISHED", stateAfterFirstPublish.CurriculumStatus);
        Assert.Equal("PUBLISHED", (await harness.ReadPublicationStateDirectFromSqlAsync([litFlow.Id])).CurriculumStatus);
        // Publishing learning materials must leave the explicit admissions decision to the manager.
        Assert.Equal("DRAFT", stateAfterFirstPublish.RuleSetStatus);
        Assert.All(stateAfterFirstPublish.FlowPublishedAt.Values, publishedAt => Assert.NotNull(publishedAt));

        // Repeated Publish on either flow must be idempotent without duplicates or modifications.
        await harness.PostPublishAsync(mathFlow.Id, revision: 1);
        Assert.False(await harness.CommitAsync(litFlow, publish: true));

        var rowsAfterRepeat = await harness.ReadLessonRowsDirectFromSqlAsync(harness.AllLessonIds);
        var stateAfterRepeat = await harness.ReadPublicationStateDirectFromSqlAsync([mathFlow.Id, litFlow.Id]);
        Assert.Equal(3, await harness.CountLessonContentsForCurriculumDirectFromSqlAsync());
        Assert.Equal(2, await harness.CountExamComponentsForTrackDirectFromSqlAsync());
        foreach (var id in harness.AllLessonIds)
        {
            Assert.Equal(publishedRows[id].ContentJson, rowsAfterRepeat[id].ContentJson);
            Assert.Equal(publishedRows[id].ApprovedAt, rowsAfterRepeat[id].ApprovedAt);
        }
        Assert.Equal(stateAfterFirstPublish.FlowPublishedAt[mathFlow.Id], stateAfterRepeat.FlowPublishedAt[mathFlow.Id]);
        Assert.Equal(stateAfterFirstPublish.FlowPublishedAt[litFlow.Id], stateAfterRepeat.FlowPublishedAt[litFlow.Id]);
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task SqlServer_Publish_RejectsAndRollsBackOnMissingInvalidOrMismatchedLessonIdentity()
    {
        var cs = GetRequiredLocalDbCrudConnectionString();
        await using var harness = new SqlBlueprintHarness(cs);
        await harness.InitializeAsync();

        var mathFlow = await harness.CreateSubjectFlowAsync($"Toán_{harness.Suffix}", [
            ("Chương 1", "Bài Toán Rollback", "SGK Toán 9, trang 12 • SBT Toán 9, trang 15")
        ]);
        var litFlow = await harness.CreateSubjectFlowAsync($"Văn_{harness.Suffix}", [
            ("Chương 1", "Bài Văn Rollback", "SGK Ngữ Văn 9, trang 30")
        ]);

        await harness.PostReviewRuleSourceAsync(mathFlow.Id, revision: 1);
        await harness.PostAcceptLessonClaimsAsync(mathFlow.Id, revision: 1, mathFlow.Lessons);
        await harness.PostAcceptLessonClaimsAsync(litFlow.Id, revision: 1, litFlow.Lessons);
        await harness.PostReviewCitationsAsync(mathFlow.Id, revision: 1, [
            new BlueprintFlow.CitationReviewDecision(mathFlow.Lessons[0].Id, "SGK Toán 9, trang 12", "VERIFIED", "https://example.edu.vn/12", "Đã duyệt Toán."),
            new BlueprintFlow.CitationReviewDecision(mathFlow.Lessons[0].Id, "SBT Toán 9, trang 15", "VERIFIED", "https://example.edu.vn/15", "Đã duyệt SBT.")
        ]);
        await harness.PostReviewCitationsAsync(litFlow.Id, revision: 1, [
            new BlueprintFlow.CitationReviewDecision(litFlow.Lessons[0].Id, "SGK Ngữ Văn 9, trang 30", "VERIFIED", "https://example.edu.vn/30", "Đã duyệt Văn.")
        ]);
        await harness.CommitAsync(mathFlow, publish: false);
        await harness.CommitAsync(litFlow, publish: false);

        // Subject 1 is completely reviewed; revert Subject 2's citation to UNVERIFIED -> Publish must fail and roll back everything.
        var acceptedLitLesson = (await harness.ReadCurrentLessonsDirectFromSqlAsync(litFlow.Id, 1))[0];
        await harness.OverwriteHistoryCitationsDirectInSqlAsync(litFlow.Id, [
            acceptedLitLesson with
            {
                CitationReviews = [new BlueprintCitationEvidence("SGK Ngữ Văn 9, trang 30", "UNVERIFIED", null, null, null, null)]
            }
        ]);

        var baselineLessons = await harness.ReadLessonRowsDirectFromSqlAsync(harness.AllLessonIds);
        await Assert.ThrowsAsync<AcademicValidationException>(() => harness.CommitAsync(mathFlow, publish: true));
        await AssertRollbackPreservedDraftStateAsync(harness, baselineLessons, [mathFlow.Id, litFlow.Id]);

        // Review Subject 2 validly, then tamper with Subject 2's LessonContent provenance in SQL so it fails AFTER Subject 1 passes.
        await harness.PostReviewCitationsAsync(litFlow.Id, revision: 1, [
            new BlueprintFlow.CitationReviewDecision(litFlow.Lessons[0].Id, "SGK Ngữ Văn 9, trang 30", "VERIFIED", "https://example.edu.vn/30", "Đã duyệt Văn.")
        ]);

        var originalLitJson = baselineLessons[litFlow.Lessons[0].Id].ContentJson;
        var tamperedLitJson = originalLitJson.Replace("\"pageId\":\"page-1\"", "\"pageId\":\"tampered-page\"", StringComparison.Ordinal);
        Assert.NotEqual(originalLitJson, tamperedLitJson);
        await harness.UpdateLessonContentJsonDirectInSqlAsync(litFlow.Lessons[0].Id, tamperedLitJson);
        baselineLessons = await harness.ReadLessonRowsDirectFromSqlAsync(harness.AllLessonIds);

        await Assert.ThrowsAsync<AcademicValidationException>(() => harness.CommitAsync(mathFlow, publish: true));
        await AssertRollbackPreservedDraftStateAsync(harness, baselineLessons, [mathFlow.Id, litFlow.Id]);

        // Also test mismatched SourceMaterialId on Subject 2's LessonContent -> rejected and rolled back.
        await harness.UpdateLessonContentJsonDirectInSqlAsync(litFlow.Lessons[0].Id, originalLitJson);
        await harness.UpdateLessonSourceMaterialIdDirectInSqlAsync(litFlow.Lessons[0].Id, null);
        baselineLessons = await harness.ReadLessonRowsDirectFromSqlAsync(harness.AllLessonIds);
        await Assert.ThrowsAsync<AcademicValidationException>(() => harness.CommitAsync(mathFlow, publish: true));
        await AssertRollbackPreservedDraftStateAsync(harness, baselineLessons, [mathFlow.Id, litFlow.Id]);
        await harness.UpdateLessonSourceMaterialIdDirectInSqlAsync(litFlow.Lessons[0].Id, litFlow.Lessons[0].SourceId);

        // Also test invalid citation directly in History (VERIFIED without evidence) -> rejected and rolled back.
        await harness.OverwriteHistoryCitationsDirectInSqlAsync(litFlow.Id, [
            acceptedLitLesson with
            {
                CitationReviews =
                [
                    new BlueprintCitationEvidence("SGK Ngữ Văn 9, trang 30", "VERIFIED", null, harness.UserId, DateTime.UtcNow, "Thiếu bằng chứng")
                ]
            }
        ]);
        baselineLessons = await harness.ReadLessonRowsDirectFromSqlAsync(harness.AllLessonIds);

        await Assert.ThrowsAsync<AcademicValidationException>(() => harness.CommitAsync(mathFlow, publish: true));
        await AssertRollbackPreservedDraftStateAsync(harness, baselineLessons, [mathFlow.Id, litFlow.Id]);

        // Restore valid citation reviews, then test mid-transaction rollback after SaveChangesAsync when a cohort member is already marked published.
        await harness.PostReviewCitationsAsync(litFlow.Id, revision: 1, [
            new BlueprintFlow.CitationReviewDecision(litFlow.Lessons[0].Id, "SGK Ngữ Văn 9, trang 30", "VERIFIED", "https://example.edu.vn/30", "Đã duyệt Văn.")
        ]);
        await harness.SetFlowPublishedAtDirectInSqlAsync(litFlow.Id, DateTime.UtcNow.AddMinutes(-5));
        try
        {
            await Assert.ThrowsAsync<AcademicValidationException>(() => harness.CommitAsync(mathFlow, publish: true));
        }
        finally
        {
            await harness.SetFlowPublishedAtDirectInSqlAsync(litFlow.Id, null);
        }
        await AssertRollbackPreservedDraftStateAsync(harness, baselineLessons, [mathFlow.Id, litFlow.Id]);
    }

    private static async Task AssertRollbackPreservedDraftStateAsync(
        SqlBlueprintHarness harness,
        IReadOnlyDictionary<Guid, SqlLessonRow> baselineLessons,
        Guid[] flowIds)
    {
        var currentLessons = await harness.ReadLessonRowsDirectFromSqlAsync(harness.AllLessonIds);
        foreach (var id in harness.AllLessonIds)
        {
            Assert.Equal("DRAFT", currentLessons[id].ApprovalStatus);
            Assert.Null(currentLessons[id].ApprovedAt);
            Assert.Null(currentLessons[id].ApprovedBy);
            Assert.Equal(baselineLessons[id].ContentJson, currentLessons[id].ContentJson);
        }

        var state = await harness.ReadPublicationStateDirectFromSqlAsync(flowIds);
        Assert.Equal("DRAFT", state.CurriculumStatus);
        Assert.Equal("DRAFT", state.RuleSetStatus);
        Assert.All(state.FlowPublishedAt.Values, publishedAt => Assert.Null(publishedAt));
    }

    private static void AssertMathLesson1(SqlLessonRow row, BlueprintLesson lesson)
    {
        using var doc = JsonDocument.Parse(row.ContentJson);
        var root = doc.RootElement;
        Assert.Equal(lesson.Title, root.GetProperty("title").GetString());
        Assert.Equal(lesson.Body, root.GetProperty("body").GetString());
        Assert.Equal(lesson.Objective, root.GetProperty("objective").GetString());
        Assert.Equal(lesson.Book, root.GetProperty("provenance").GetProperty("deepTutorBookId").GetString());
        Assert.Equal(lesson.SourceId, root.GetProperty("provenance").GetProperty("sourceId").GetGuid());

        var citations = root.GetProperty("citations").EnumerateArray().ToArray();
        Assert.Equal(2, citations.Length);

        Assert.Equal("SGK Toán 9, trang 12", citations[0].GetProperty("value").GetString());
        Assert.Equal("VERIFIED", citations[0].GetProperty("status").GetString());
        Assert.Equal("https://example.edu.vn/toan9#12", citations[0].GetProperty("evidence").GetString());
        Assert.NotEqual(Guid.Empty, citations[0].GetProperty("reviewedBy").GetGuid());
        Assert.True(citations[0].GetProperty("reviewedAt").GetDateTime() <= DateTime.UtcNow.AddMinutes(1));
        Assert.Equal("Khớp trang 12 SGK.", citations[0].GetProperty("note").GetString());

        Assert.Equal("SBT Toán 9, trang 15", citations[1].GetProperty("value").GetString());
        Assert.Equal("VERIFIED", citations[1].GetProperty("status").GetString());
        Assert.Equal("https://example.edu.vn/sbt-toan9#15", citations[1].GetProperty("evidence").GetString());
        Assert.NotEqual(Guid.Empty, citations[1].GetProperty("reviewedBy").GetGuid());
        Assert.Equal("Đã bổ sung bản scan trang 15 SBT.", citations[1].GetProperty("note").GetString());
    }

    private static void AssertSingleVerifiedLesson(SqlLessonRow row, BlueprintLesson lesson, string value, string evidence, string note)
    {
        using var doc = JsonDocument.Parse(row.ContentJson);
        var citations = doc.RootElement.GetProperty("citations").EnumerateArray().ToArray();
        var item = Assert.Single(citations);
        Assert.Equal(value, item.GetProperty("value").GetString());
        Assert.Equal("VERIFIED", item.GetProperty("status").GetString());
        Assert.Equal(evidence, item.GetProperty("evidence").GetString());
        Assert.Equal(note, item.GetProperty("note").GetString());
        Assert.Equal(lesson.Body, doc.RootElement.GetProperty("body").GetString());
    }

    private static void AssertLitLesson1(SqlLessonRow row, BlueprintLesson lesson)
    {
        using var doc = JsonDocument.Parse(row.ContentJson);
        var citations = doc.RootElement.GetProperty("citations").EnumerateArray().ToArray();
        Assert.Equal(2, citations.Length);

        Assert.Equal("SGK Ngữ Văn 9, trang 25", citations[0].GetProperty("value").GetString());
        Assert.Equal("VERIFIED", citations[0].GetProperty("status").GetString());
        Assert.Equal("https://example.edu.vn/van9#25", citations[0].GetProperty("evidence").GetString());
        Assert.Equal("Đã bổ sung minh chứng trang 25.", citations[0].GetProperty("note").GetString());

        Assert.Equal("Hướng dẫn đọc, trang 27", citations[1].GetProperty("value").GetString());
        Assert.Equal("VERIFIED", citations[1].GetProperty("status").GetString());
        Assert.Equal("https://example.edu.vn/van9#27", citations[1].GetProperty("evidence").GetString());
        Assert.Equal("Đã đối chiếu tài liệu hướng dẫn.", citations[1].GetProperty("note").GetString());
        Assert.Equal(lesson.Title, doc.RootElement.GetProperty("title").GetString());
    }

    private static async Task ReviewVerifiedFlowAsync(SqlBlueprintHarness harness, SubjectFlowSetup flow)
    {
        await harness.PostAcceptLessonClaimsAsync(flow.Id, 1, flow.Lessons);
        var decisions = flow.Lessons.SelectMany(lesson => BlueprintBook.CitationsForReview(lesson).Select(citation =>
            new BlueprintFlow.CitationReviewDecision(lesson.Id, citation.Text, "VERIFIED",
                $"https://example.edu.vn/{lesson.Id:N}", "Đã đối chiếu trong kiểm thử."))).ToArray();
        await harness.PostReviewCitationsAsync(flow.Id, 1, decisions);
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task SqlServer_SequentialPublication_ReusesPublishedCommonCurriculaAcrossTracksAndSchools()
    {
        var cs = GetRequiredLocalDbCrudConnectionString();
        await using var harness = new SqlBlueprintHarness(cs);
        await harness.InitializeAsync();

        var (trackBId, trackBCode) = await harness.CreateSequentialTrackAsync();
        var schoolBId = await harness.CreateSecondSchoolAsync(trackBId);

        var mathCommon = await harness.CreateSubjectFlowAsync($"Toán_{harness.Suffix}", [("Chương 1", "Bài Toán chung", "SGK Toán chung, trang 1")]);
        var litCommon = await harness.CreateSubjectFlowAsync($"Văn_{harness.Suffix}", [("Chương 1", "Bài Ngữ văn chung", "SGK Ngữ văn chung, trang 2")]);
        var engCommon = await harness.CreateSubjectFlowAsync($"Anh_{harness.Suffix}", [("Chương 1", "Bài Tiếng Anh chung", "SGK Tiếng Anh chung, trang 3")]);
        var mathSpec = await harness.CreateSubjectFlowAsync($"ToánTex_{harness.Suffix}", [("Chương 1", "Bài Toán chuyên", "SGK Toán chuyên, trang 4")]);
        var trackAFlows = new[] { mathCommon, litCommon, engCommon, mathSpec };

        foreach (var flow in trackAFlows) await ReviewVerifiedFlowAsync(harness, flow);
        await harness.PostReviewRuleSourceAsync(mathCommon.Id, 1);
        foreach (var flow in trackAFlows) await harness.CommitAsync(flow, publish: false);

        await harness.PostPublishAsync(mathCommon.Id, 1);
        foreach (var flow in trackAFlows)
        {
            var state = await harness.ReadCurriculumStateAsync(flow.CurriculumId);
            Assert.Equal("PUBLISHED", state.Status);
            Assert.NotNull(state.PublishedAt);
        }

        var commonFlows = new[] { mathCommon, litCommon, engCommon };
        var commonStatesBefore = new Dictionary<Guid, (string Status, DateTime? PublishedAt)>();
        var commonCountsBefore = new Dictionary<Guid, int>();
        foreach (var flow in commonFlows)
        {
            commonStatesBefore[flow.CurriculumId] = await harness.ReadCurriculumStateAsync(flow.CurriculumId);
            commonCountsBefore[flow.CurriculumId] = await harness.CountLessonContentsForCurriculumAsync(flow.CurriculumId);
        }
        var commonLessonIds = commonFlows.SelectMany(flow => flow.Lessons.Select(lesson => lesson.Id)).ToArray();
        var commonRowsBefore = await harness.ReadLessonRowsDirectFromSqlAsync(commonLessonIds);

        foreach (var subject in new[] { $"Toán_{harness.Suffix}", $"Văn_{harness.Suffix}", $"Anh_{harness.Suffix}" })
            await harness.LinkSubjectToTrackAsync(subject, trackBId);

        var physSpec = await harness.CreateSubjectFlowAsync($"Vật lí_{harness.Suffix}",
            [("Chương 1", "Bài Vật lí chuyên", "SGK Vật lí chuyên, trang 5")], trackId: trackBId);
        await ReviewVerifiedFlowAsync(harness, physSpec);
        await harness.PostReviewRuleSourceAsync(physSpec.Id, 1);
        await harness.CommitAsync(physSpec, publish: false);
        Assert.Equal(1, await harness.CountFlowsForTrackAsync(trackBId));

        await harness.PostPublishAsync(physSpec.Id, 1);

        var physState = await harness.ReadCurriculumStateAsync(physSpec.CurriculumId);
        Assert.Equal("PUBLISHED", physState.Status);
        Assert.Equal(1, await harness.CountFlowsForTrackAsync(trackBId));

        foreach (var flow in commonFlows)
        {
            Assert.Equal(commonStatesBefore[flow.CurriculumId], await harness.ReadCurriculumStateAsync(flow.CurriculumId));
            Assert.Equal(commonCountsBefore[flow.CurriculumId], await harness.CountLessonContentsForCurriculumAsync(flow.CurriculumId));
        }
        var commonRowsAfter = await harness.ReadLessonRowsDirectFromSqlAsync(commonLessonIds);
        foreach (var id in commonLessonIds)
        {
            Assert.Equal(commonRowsBefore[id].ContentJson, commonRowsAfter[id].ContentJson);
            Assert.Equal(commonRowsBefore[id].ApprovedAt, commonRowsAfter[id].ApprovedAt);
            Assert.Equal(commonRowsBefore[id].ApprovedBy, commonRowsAfter[id].ApprovedBy);
        }

        var summary = await harness.Client.GetFromJsonAsync<JsonElement>(
            $"/api/academic/configuration-summary?schoolId={schoolBId}&year=2027");
        var offering = Assert.Single(summary.GetProperty("offerings").EnumerateArray());
        Assert.Equal(trackBCode, offering.GetProperty("track").GetProperty("code").GetString());
        var summaryCurriculumIds = offering.GetProperty("curricula").EnumerateArray()
            .Select(curriculum => curriculum.GetProperty("id").GetGuid()).ToHashSet();
        Assert.Contains(mathCommon.CurriculumId, summaryCurriculumIds);
        Assert.Contains(litCommon.CurriculumId, summaryCurriculumIds);
        Assert.Contains(engCommon.CurriculumId, summaryCurriculumIds);
        Assert.Contains(physSpec.CurriculumId, summaryCurriculumIds);
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task SqlServer_Publish_RejectsRequiredWithoutPublishedOrApprovedDraft_ThenAllowsInactiveAndOptional()
    {
        var cs = GetRequiredLocalDbCrudConnectionString();
        await using var harness = new SqlBlueprintHarness(cs);
        await harness.InitializeAsync();

        var (trackBId, _) = await harness.CreateSequentialTrackAsync();
        var commonComponentIds = new List<Guid>();
        foreach (var subject in new[] { $"Toán_{harness.Suffix}", $"Văn_{harness.Suffix}", $"Anh_{harness.Suffix}" })
        {
            var (componentId, _) = await harness.LinkSubjectToTrackAsync(subject, trackBId);
            commonComponentIds.Add(componentId);
        }

        var physSpec = await harness.CreateSubjectFlowAsync($"Vật lí_{harness.Suffix}",
            [("Chương 1", "Bài Vật lí chuyên", "SGK Vật lí chuyên, trang 5")], trackId: trackBId);
        await ReviewVerifiedFlowAsync(harness, physSpec);
        await harness.PostReviewRuleSourceAsync(physSpec.Id, 1);
        await harness.CommitAsync(physSpec, publish: false);

        var exception = await Assert.ThrowsAsync<AcademicValidationException>(() => harness.CommitAsync(physSpec, publish: true));
        Assert.Contains("bắt buộc", exception.Message);
        Assert.Equal("DRAFT", (await harness.ReadCurriculumStateAsync(physSpec.CurriculumId)).Status);
        Assert.Null((await harness.ReadPublicationStateDirectFromSqlAsync([physSpec.Id])).FlowPublishedAt[physSpec.Id]);

        foreach (var componentId in commonComponentIds)
            await harness.SetTrackComponentFlagsAsync(trackBId, componentId, isActive: false);
        await harness.SetTrackComponentFlagsAsync(trackBId, physSpec.ComponentId, isRequired: false);

        Assert.True(await harness.CommitAsync(physSpec, publish: true));
        Assert.Equal("PUBLISHED", (await harness.ReadCurriculumStateAsync(physSpec.CurriculumId)).Status);
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task ManagerRoutesIsolateJobsDraftsAndReplay()
    {
        var cs = GetRequiredLocalDbCrudConnectionString();
        await using var a = new SqlBlueprintHarness(cs);
        await using var b = new SqlBlueprintHarness(cs);
        await a.InitializeAsync();
        await b.InitializeAsync();
        var flow = await a.CreateSubjectFlowAsync($"Toán_{a.Suffix}", [("I", "Private", "ref")]);
        var client = a.Client;
        const string root = "/api/academic";
        var response = await client.PostAsJsonAsync($"{root}/curricula", new { code = $"QA-{a.Suffix}", name = "Private" });
        response.EnsureSuccessStatusCode();
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await using var db = new ExamReadinessDbContext(new DbContextOptionsBuilder<ExamReadinessDbContext>().UseSqlServer(cs).Options);
        try
        {
            var classic = await a.Staging.CreateJobAsync(id, a.UserId, "retry", default);
            var other = await a.Staging.CreateJobAsync(id, a.UserId, "other", default);
            var blueprint = await a.Staging.CreateJobAsync(flow.Id, a.UserId, "retry", default, blueprint: true);
            foreach (var job in new[] { classic, other, blueprint })
            {
                job.Status = "COMPLETED";
                job.LastError = "private-error";
                job.ExternalBookId = flow.Lessons[0].Book;
                job.PageIds = [flow.Lessons[0].Page];
                await a.Staging.SaveJobAsync(job, default);
            }
            foreach (var job in new[] { classic, other })
            {
                var unit = new CurriculumUnit { Id = Guid.NewGuid(), CurriculumVersionId = id, UnitType = "LESSON",
                    Title = "same", SortOrder = job == classic ? 1 : 2, IsActive = true };
                db.CurriculumUnits.Add(unit);
                await db.SaveChangesAsync();
                db.LessonContents.Add(new LessonContent { Id = Guid.NewGuid(), CurriculumUnitId = unit.Id, ContentType = "TEXT",
                    Title = "same", VersionNo = 1, ApprovalStatus = "DRAFT", CreatedAt = DateTime.UtcNow,
                    ContentJson = JsonSerializer.Serialize(new { body = "private", provenance = new {
                        generationJobId = job.Id, deepTutorBookId = job.ExternalBookId, pageId = job.PageIds[0] } }) });
                await db.SaveChangesAsync();
            }
            var lessonId = db.LessonContents.Local.First().Id;
            var jobs = $"{root}/generation-jobs";
            var curricula = $"{root}/curricula/{id}";
            var retry = new { idempotencyKey = "retry" };
            client.DefaultRequestHeaders.Authorization = a.AsManager(b.UserId);
            Assert.Empty((await client.GetFromJsonAsync<JsonElement[]>(jobs))!);
            foreach (var path in new[] { $"{jobs}/{classic.Id}", $"{jobs}/{classic.Id}/lesson-drafts",
                $"{jobs}/{blueprint.Id}", $"{jobs}/{blueprint.Id}/lesson-drafts", $"{curricula}/lesson-drafts",
                $"{curricula}/units", $"{root}/sources/{flow.Lessons[0].SourceId}/status" })
            {
                var denied = await client.GetAsync(path);
                Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
                Assert.DoesNotContain("private", await denied.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
            }
            Assert.Equal(HttpStatusCode.NotFound, (await client.PatchAsJsonAsync($"{root}/lessons/{lessonId}", new { title = "B" })).StatusCode);
            Assert.Equal(HttpStatusCode.Gone, (await client.PostAsJsonAsync($"{curricula}/generate-draft", retry)).StatusCode);
            var wrong = await a.Staging.CreateJobAsync(id, b.UserId, "retry", default);
            Assert.NotEqual(classic.Id, wrong.Id);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{jobs}/{wrong.Id}")).StatusCode);
            client.DefaultRequestHeaders.Authorization = a.AsManager(a.UserId);
            await a.PostAcceptLessonClaimsAsync(flow.Id, 1, flow.Lessons);
            await a.PostReviewCitationsAsync(flow.Id, 1,
                [new BlueprintFlow.CitationReviewDecision(flow.Lessons[0].Id, "ref", "VERIFIED", "https://example.edu.vn/ref", "checked")]);
            await a.PostReviewRuleSourceAsync(flow.Id, 1);
            await a.CommitAsync(flow, false);
            var shared = await a.CreateSubjectFlowAsync($"Văn_{a.Suffix}", [("II","Foreign lesson","ref")], b.UserId);
            client.DefaultRequestHeaders.Authorization = a.AsManager(b.UserId);
            await a.PostAcceptLessonClaimsAsync(shared.Id, 1, shared.Lessons);
            await a.PostReviewCitationsAsync(shared.Id, 1,
                [new BlueprintFlow.CitationReviewDecision(shared.Lessons[0].Id, "ref", "VERIFIED", "https://example.edu.vn/shared-ref", "checked")]);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"{root}/flow/{shared.Id}/approve",
                new BlueprintFlow.Decision(1,10))).StatusCode);
            var collision = await a.Staging.CreateJobAsync(flow.Id, b.UserId, "retry", default);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{jobs}/{collision.Id}/lesson-drafts")).StatusCode);

            client.DefaultRequestHeaders.Authorization = a.AsManager(a.UserId);
            var visible = Assert.Single((await client.GetFromJsonAsync<LessonDraftItem[]>($"{root}/curricula/{flow.Id}/lesson-drafts"))!);
            Assert.Equal(flow.Lessons[0].Id,visible.UnitId);
            Assert.DoesNotContain("Foreign lesson",await client.GetStringAsync($"{root}/curricula/{flow.Id}/units"));
            Assert.Equal(3, (await client.GetFromJsonAsync<JsonElement[]>(jobs))!.Length);
            var retired = await client.PostAsJsonAsync($"{curricula}/generate-draft", retry);
            Assert.Equal(HttpStatusCode.Gone, retired.StatusCode);
            foreach (var job in new[] { classic, other, blueprint })
            {
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{jobs}/{job.Id}")).StatusCode);
                var draft = Assert.Single((await client.GetFromJsonAsync<LessonDraftItem[]>($"{jobs}/{job.Id}/lesson-drafts"))!);
                Assert.Contains(job.Id.ToString(), draft.ContentJson);
            }
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PatchAsJsonAsync($"{root}/lessons/{lessonId}",
                new { contentJson = "{}" })).StatusCode);
        }
        finally
        {
            var units = db.CurriculumUnits.Where(u => u.CurriculumVersionId == id);
            await db.LessonContents.Where(l => units.Any(u => u.Id == l.CurriculumUnitId)).ExecuteDeleteAsync();
            await units.ExecuteDeleteAsync();
            await db.CurriculumVersions.Where(c => c.Id == id && c.CreatedBy == a.UserId).ExecuteDeleteAsync();
        }
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task EditedRevisionRequiresFreshCitationsAndLocksAfterApproval()
    {
        await using var qa = new SqlBlueprintHarness(GetRequiredLocalDbCrudConnectionString());
        await qa.InitializeAsync();
        var setup = await qa.CreateSubjectFlowAsync($"Math_{qa.Suffix}", [("I","Parabol","ref")]);
        var lesson = setup.Lessons.Single();
        var decision = new BlueprintFlow.CitationReviewDecision(lesson.Id, "ref", "VERIFIED", "page 1", "checked");
        await qa.PostReviewCitationsAsync(setup.Id, 1, [decision]);
        var path = $"/api/academic/flow/{setup.Id}";
        var edit = new BlueprintEdit(1,lesson.SourceId,null,null,[lesson with { Body=lesson.Body+" revised" }]);
        Assert.Equal(HttpStatusCode.OK, (await qa.Client.PostAsJsonAsync(path+"/revisions", edit)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await qa.Client.PostAsJsonAsync(path+"/revisions", edit)).StatusCode);
        var approve = new BlueprintFlow.Decision(2,10);
        await qa.PostReviewRuleSourceAsync(setup.Id,2);
        await qa.PostAcceptLessonClaimsAsync(setup.Id,2,[lesson with { Body=lesson.Body+" revised" }]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await qa.Client.PostAsJsonAsync(path+"/approve", approve)).StatusCode);
        await qa.PostReviewCitationsAsync(setup.Id,2,[decision]);
        Assert.Equal(HttpStatusCode.OK, (await qa.Client.PostAsJsonAsync(path+"/approve", approve)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await qa.Client.PostAsJsonAsync(path+"/revisions", edit with { Revision=2 })).StatusCode);
        await qa.PostPublishAsync(setup.Id,2);
        Assert.Equal(HttpStatusCode.Conflict, (await qa.Client.PostAsJsonAsync(path+"/citations/review",
            new BlueprintFlow.CitationReviewRequest(2,[decision]))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await qa.Client.PostAsJsonAsync(path+"/revisions", edit with { Revision=2 })).StatusCode);
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task PendingValidationCheckpointBlocksApprovalThroughHttp()
    {
        var cs = GetRequiredLocalDbCrudConnectionString();
        await using var qa = new SqlBlueprintHarness(cs);
        await qa.InitializeAsync();
        var setup = await qa.CreateSubjectFlowAsync($"MathPending_{qa.Suffix}", [("I", "Parabol", "ref")]);
        await qa.PostReviewCitationsAsync(setup.Id, 1,
            [new BlueprintFlow.CitationReviewDecision(setup.Lessons[0].Id, "ref", "VERIFIED", "page 1", "checked")]);

        await using var connection = new SqlConnection(cs);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT History FROM dbo.academic_flows WHERE Id=@id";
        command.Parameters.AddWithValue("@id", setup.Id);
        var history = (string)(await command.ExecuteScalarAsync())!;
        var lessons = BlueprintHistory.Read(history, 1)[0].Lessons;
        var job = await qa.Staging.CreateJobAsync(setup.Id, qa.UserId, "pending-approval", default, blueprint: true);
        job.Status = "FAILED";
        job.AcademicValidationStatus = "INTERRUPTED";
        job.AcademicValidationBaseRevision = 1;
        job.AcademicValidationHistoryHash = AcademicAutoValidator.Hash(history);
        job.AcademicValidationCheckpointLessons =
            [lessons[0] with { AutomaticValidationDiagnostics = ["system: verifier timed out"] }];
        await qa.Staging.SaveJobAsync(job, default);

        var path = $"/api/academic/flow/{setup.Id}";
        var review = await qa.Client.GetFromJsonAsync<JsonElement>(path);
        Assert.Contains("system: verifier timed out",
            review.GetProperty("review").GetProperty("technicalFailures").EnumerateArray().Select(x => x.GetString()));
        Assert.False(review.GetProperty("review").GetProperty("canApprove").GetBoolean());
        var approval = await qa.Client.PostAsJsonAsync(path + "/approve", new BlueprintFlow.Decision(1, 10m));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, approval.StatusCode);
        var error = await approval.Content.ReadAsStringAsync();
        Assert.True(error.Contains("lỗi kỹ thuật", StringComparison.Ordinal) ||
            error.Contains("l\\u1ED7i k\\u1EF9 thu\\u1EADt", StringComparison.OrdinalIgnoreCase));
    }

    // Original one-page ASCII fixture, generated in memory without a binary or private PDF.
    private static byte[] MathSample()
    {
        const string text = "BT /F1 14 Tf 40 700 Td (Toan 9 - Parabol y = x^2: x = -2, 0, 2; y = 4, 0, 4.) Tj ET";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            $"<< /Length {text.Length} >>\nstream\n{text}\nendstream"
        ];
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new StringBuilder("xref\n0 6\n0000000000 65535 f \n");
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Append($"{pdf.Length:D10} 00000 n \n");
            pdf.Append($"{i+1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var start = pdf.Length;
        pdf.Append(offsets).Append($"trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task AcademicValidationResumeIsAuthorizedIdempotentAndRevisionSafe()
    {
        await using var qa = new SqlBlueprintHarness(GetRequiredLocalDbCrudConnectionString());
        await qa.InitializeAsync();
        var setup = await qa.CreateSubjectFlowAsync("ResumeMath", [("I", "Parabol", "ref")]);
        var path = $"/api/academic/flow/{setup.Id}/academic-validation/resume";
        var body = new { revision = 1, idempotencyKey = "resume-test-1" };

        var firstTask = qa.Client.PostAsJsonAsync(path, body);
        var secondTask = qa.Client.PostAsJsonAsync(path, body);
        var concurrent = await Task.WhenAll(firstTask, secondTask);
        Assert.Contains(concurrent, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(concurrent, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict));

        var replay = await qa.Client.PostAsJsonAsync(path, body);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var replayJson = await replay.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, replayJson.GetProperty("revision").GetInt32());
        Assert.True(replayJson.GetProperty("idempotentReplay").GetBoolean());

        var current = await qa.Client.GetFromJsonAsync<JsonElement>($"/api/academic/flow/{setup.Id}");
        Assert.Equal(2, current.GetProperty("revision").GetInt32());
        Assert.Equal("TECHNICAL_PENDING", replayJson.GetProperty("academicValidationStatus").GetString());

        var stale = await qa.Client.PostAsJsonAsync(path, new { revision = 1, idempotencyKey = "resume-test-2" });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        using var unauthorizedRequest = new HttpRequestMessage(HttpMethod.Post, path);
        unauthorizedRequest.Headers.Authorization = qa.AsManager(Guid.NewGuid());
        unauthorizedRequest.Content = JsonContent.Create(new { revision = 2, idempotencyKey = "resume-test-3" });
        var unauthorized = await qa.Client.SendAsync(unauthorizedRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        await qa.SetFlowApprovedAtDirectInSqlAsync(setup.Id, DateTime.UtcNow);
        var approved = await qa.Client.PostAsJsonAsync(path, new { revision = 2, idempotencyKey = "resume-test-4" });
        Assert.Equal(HttpStatusCode.Conflict, approved.StatusCode);
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task IneligibleResumeRejectsBeforeCreatingJobOrDispatchingVerifier()
    {
        var handler = new FakeVerifierHandler();
        const string keyName = "TPAI_RESUME_INELIGIBLE_FIXTURE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            await using var qa = new SqlBlueprintHarness(GetRequiredLocalDbCrudConnectionString());
            var validator = new AcademicAutoValidator(new FakeVerifierFactory(handler), new NineRouterOptions
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            await qa.InitializeAsync(validatorOverride: validator);
            var flow = await qa.CreateResumeQaFlowAsync("Ineligible");
            var path = $"/api/academic/flow/{flow}/academic-validation/resume";

            // Seed rev 1 with an already-attempted INCONCLUSIVE claim and non-technical candidate rejection.
            var flowJson = await qa.Client.GetFromJsonAsync<JsonElement>($"/api/academic/flow/{flow}");
            var cs = GetRequiredLocalDbCrudConnectionString();
            await using (var conn = new SqlConnection(cs))
            {
                await conn.OpenAsync();
                await using var read = conn.CreateCommand();
                read.CommandText = "SELECT History FROM dbo.academic_flows WHERE Id=@id";
                read.Parameters.AddWithValue("@id", flow);
                var history = BlueprintHistory.Read((string)(await read.ExecuteScalarAsync())!, 1);
                var updatedLessons = history[0].Lessons.Select(l =>
                {
                    var claims = BlueprintBook.ClaimsForReview(l).Select(c =>
                        c with
                        {
                            MachineResult = "INCONCLUSIVE",
                            MachineOutcome = "partial",
                            MachineRationale = "Source lacks explicit general formula.",
                            MachineVerifierVersion = AcademicAutoValidator.Version + "/fixture",
                            MachineVerifiedAt = DateTime.UtcNow
                        }).ToArray();
                    var diags = claims.Select(c =>
                        $"{c.BlockId}: localized candidate did not pass complete source revalidation; original block remains authoritative " +
                        $"[op={Guid.NewGuid():D}; stage=candidate_claim_revalidation; classification=insufficient_evidence; result=INCONCLUSIVE; outcome=partial]").ToArray();
                    return l with { ClaimEvidence = claims, AutomaticValidationDiagnostics = diags };
                }).ToArray();
                var nextHistory = BlueprintHistory.Write([new BlueprintRevision("seed", updatedLessons)]);
                await using var write = conn.CreateCommand();
                write.CommandText = "UPDATE dbo.academic_flows SET History=@h WHERE Id=@id";
                write.Parameters.AddWithValue("@h", nextHistory);
                write.Parameters.AddWithValue("@id", flow);
                Assert.Equal(1, await write.ExecuteNonQueryAsync());
            }

            var jobsBefore = (await qa.Staging.ListJobsAsync(default)).Count(j => j.CurriculumVersionId == flow);
            var callsBefore = handler.ClaimCalls.Values.Sum();

            var response = await qa.Client.PostAsJsonAsync(path, new { revision = 1, idempotencyKey = "resume-ineligible-1" });
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var err = await response.Content.ReadAsStringAsync();
            Assert.Contains("Không còn tác vụ kiểm định tự động hữu ích", err);

            var jobsAfter = (await qa.Staging.ListJobsAsync(default)).Count(j => j.CurriculumVersionId == flow);
            Assert.Equal(jobsBefore, jobsAfter);
            Assert.Equal(callsBefore, handler.ClaimCalls.Values.Sum());

            var stale = await qa.Client.PostAsJsonAsync(path, new { revision = 99, idempotencyKey = "resume-ineligible-stale" });
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
            Assert.Equal(jobsBefore, (await qa.Staging.ListJobsAsync(default)).Count(j => j.CurriculumVersionId == flow));

            var afterFlow = await qa.Client.GetFromJsonAsync<JsonElement>($"/api/academic/flow/{flow}");
            Assert.Equal(1, afterFlow.GetProperty("revision").GetInt32());
            Assert.False(afterFlow.GetProperty("review").GetProperty("canResumeValidation").GetBoolean());
            Assert.Equal(0, afterFlow.GetProperty("review").GetProperty("technicalFailures").GetArrayLength());
            Assert.False(afterFlow.GetProperty("review").GetProperty("canApprove").GetBoolean());
            Assert.False(flowJson.GetProperty("review").GetProperty("canApprove").GetBoolean());
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task ResumeRecoveryRejectsChangedCheckpointAndAcceptsExactPersistedResult()
    {
        var handler = new FakeVerifierHandler();
        const string keyName = "TPAI_RESUME_DISPOSABLE_FIXTURE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            await using var qa = new SqlBlueprintHarness(GetRequiredLocalDbCrudConnectionString());
            var validator = new AcademicAutoValidator(new FakeVerifierFactory(handler), new NineRouterOptions
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            await qa.InitializeAsync(validatorOverride: validator);
            var flow = await qa.CreateResumeQaFlowAsync("Disposable");
            var path = $"/api/academic/flow/{flow}/academic-validation/resume";
            var body = new { revision = 1, idempotencyKey = "resume-crash-window" };
            Assert.Equal(HttpStatusCode.OK, (await qa.Client.PostAsJsonAsync(path, body)).StatusCode);
            var job = Assert.Single(await qa.Staging.ListJobsAsync(default), j =>
                j.CurriculumVersionId == flow && j.AcademicValidationBaseRevision == 1);
            Assert.NotNull(job.AcademicValidationResultHistoryHash);
            var persisted = job.AcademicValidationCheckpointLessons!.ToArray();
            job.Status = "RUNNING";
            job.AcademicValidationResultRevision = null;
            job.AcademicValidationCheckpointLessons![0] = persisted[0] with
                { AutomaticValidationDiagnostics = ["b-first: verifier timed out"] };
            await qa.Staging.SaveJobAsync(job, default);

            Assert.Equal(HttpStatusCode.Conflict, (await qa.Client.PostAsJsonAsync(path, body)).StatusCode);
            job.AcademicValidationCheckpointLessons = persisted;
            await qa.Staging.SaveJobAsync(job, default);
            var replay = await qa.Client.PostAsJsonAsync(path, body);
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            var replayBody = await replay.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(replayBody.GetProperty("idempotentReplay").GetBoolean());
            Assert.Equal(2, replayBody.GetProperty("revision").GetInt32());
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task ResumeCompareAndSwapRejectsCaseOnlyConcurrentHistoryChange()
    {
        var cs = GetRequiredLocalDbCrudConnectionString();
        await using var qa = new SqlBlueprintHarness(cs);
        var handler = new MutatingHistoryVerifier(cs);
        const string keyName = "TPAI_RESUME_CAS_FIXTURE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(new FakeVerifierFactory(handler), new NineRouterOptions
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName
            });
            await qa.InitializeAsync(validatorOverride: validator);
            var flow = await qa.CreateResumeQaFlowAsync("Cas");
            handler.FlowId = flow;
            async Task<(int Revision, string History)> ReadPersistedHistory()
            {
                await using var connection = new SqlConnection(cs);
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT Revision, History FROM dbo.academic_flows WHERE Id=@id";
                command.Parameters.AddWithValue("@id", flow);
                await using var reader = await command.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                return (reader.GetInt32(0), reader.GetString(1));
            }
            var before = await ReadPersistedHistory();
            var marker = before.History.IndexOf("QA-FIRST-Cas", StringComparison.Ordinal);
            Assert.True(marker >= 0);
            var expectedHistory = before.History.Remove(marker, 1).Insert(marker, "q");
            var response = await qa.Client.PostAsJsonAsync($"/api/academic/flow/{flow}/academic-validation/resume",
                new { revision = 1, idempotencyKey = "resume-cas" });
            Assert.True(handler.Mutated);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var persisted = await ReadPersistedHistory();
            Assert.Equal(1, persisted.Revision);
            Assert.Equal(expectedHistory, persisted.History);
            var rawCurrent = await qa.Client.GetStringAsync($"/api/academic/flow/{flow}");
            var current = JsonDocument.Parse(rawCurrent).RootElement;
            Assert.Equal(1, current.GetProperty("revision").GetInt32());
            Assert.Single(current.GetProperty("history").EnumerateArray());
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task AcademicRecovery_ReconcilesPersistedDeepTutorCommitAfterSqlCheckpointFailure()
    {
        var fixtureUrl = Environment.GetEnvironmentVariable("TPAI_TEST_DEEPTUTOR_RECOVERY_FIXTURE_URL");
        Assert.True(Uri.TryCreate(fixtureUrl, UriKind.Absolute, out var fixtureUri));
        Assert.True(fixtureUri!.IsLoopback);
        Assert.Equal(Uri.UriSchemeHttp, fixtureUri.Scheme);
        Assert.False(fixtureUri.UserInfo.Length > 0 || fixtureUri.Query.Length > 0 || fixtureUri.Fragment.Length > 0);

        var connectionString = GetRequiredLocalDbCrudConnectionString();
        var verifier = new RecoveryVerifierHandler(fixtureUrl!);
        var failFirstHistoryWrite = new FailAcademicHistoryWriteOnceInterceptor();
        const string keyName = "TPAI_DISPOSABLE_RECOVERY_VERIFIER_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            await using var qa = new SqlBlueprintHarness(connectionString);
            var validator = new AcademicAutoValidator(new FakeVerifierFactory(verifier), new NineRouterOptions
            {
                BaseUrl = "http://fixture.invalid/v1",
                ComboModel = "fixture",
                ApiKeyEnv = keyName
            });
            await qa.InitializeAsync(
                validatorOverride: validator,
                deepTutorBaseUrl: fixtureUrl,
                commandInterceptor: failFirstHistoryWrite);

            const string bookId = "bk-mf1-gate1-recovery";
            var flowId = await qa.CreateRecoveryQaFlowAsync(bookId);
            var path = $"/api/academic/flow/{flowId}/academic-validation/resume";
            var body = new { revision = 1, idempotencyKey = "deep-tutor-commit-sql-checkpoint-window" };

            var interrupted = await qa.Client.PostAsJsonAsync(path, body);
            var interruptedBody = await interrupted.Content.ReadAsStringAsync();
            Assert.True(interrupted.StatusCode == HttpStatusCode.Conflict,
                $"Expected injected SQL interruption, received {(int)interrupted.StatusCode}: {interruptedBody}");
            Assert.True(failFirstHistoryWrite.Injected);

            var job = Assert.Single(await qa.Staging.ListJobsAsync(default),
                candidate => candidate.CurriculumVersionId == flowId && candidate.AcademicValidationBaseRevision == 1);
            var recovery = Assert.IsType<AcademicBlockRecoveryCheckpoint>(job.AcademicRecoveryCheckpoint);
            Assert.Equal("COMMITTED", recovery.Status);
            Assert.NotEqual(Guid.Empty, recovery.OperationId);
            Assert.NotNull(recovery.CandidateHash);

            var afterInterruption = await ReadRecoveryFixtureAsync(fixtureUrl!);
            Assert.Equal(bookId, afterInterruption.GetProperty("book_id").GetString());
            Assert.Equal(2, afterInterruption.GetProperty("book_revision").GetInt32());
            Assert.Equal(RecoverySourceText,
                afterInterruption.GetProperty("block_payload").GetProperty("body").GetString());
            Assert.Equal(1, afterInterruption.GetProperty("generation_calls").GetInt32());
            var operation = Assert.Single(afterInterruption.GetProperty("operations").EnumerateArray());
            Assert.Equal(recovery.OperationId, operation.GetProperty("operation_id").GetGuid());
            Assert.Equal("COMMITTED", operation.GetProperty("status").GetString());
            Assert.Equal(recovery.CandidateHash, operation.GetProperty("candidate_hash").GetString());
            var reopenedJob = Assert.Single(await qa.ReopenStagingStore().ListJobsAsync(default),
                candidate => candidate.CurriculumVersionId == flowId && candidate.AcademicValidationBaseRevision == 1);
            Assert.Equal(recovery.OperationId, reopenedJob.AcademicRecoveryCheckpoint?.OperationId);
            using (var fixtureClient = new HttpClient())
            {
                using var restarted = await fixtureClient.PostAsync(fixtureUrl.TrimEnd('/') + "/__fixture/restart-store", null);
                restarted.EnsureSuccessStatusCode();
            }
            var afterStoreRestart = await ReadRecoveryFixtureAsync(fixtureUrl!);
            Assert.Equal(2, afterStoreRestart.GetProperty("book_revision").GetInt32());
            Assert.Equal(1, afterStoreRestart.GetProperty("generation_calls").GetInt32());
            Assert.Equal(recovery.OperationId,
                Assert.Single(afterStoreRestart.GetProperty("operations").EnumerateArray())
                    .GetProperty("operation_id").GetGuid());

            var beforeResume = await ReadRecoveryFlowAsync(connectionString, flowId);
            Assert.Equal(1, beforeResume.Revision);
            var originalLesson = Assert.Single(BlueprintHistory.Read(beforeResume.History, beforeResume.Revision)[0].Lessons!);
            Assert.Equal(RecoveryOriginalText, originalLesson.Blocks.Single().Text);
            Assert.Null(beforeResume.ApprovedAt);
            Assert.Null(beforeResume.PublishedAt);

            var coverageCallsBeforeResume = verifier.CoverageBookRevisions.Count;
            var resumed = await qa.Client.PostAsJsonAsync(path, body);
            Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
            Assert.True(failFirstHistoryWrite.Injected);

            var afterResume = await ReadRecoveryFlowAsync(connectionString, flowId);
            Assert.Equal(2, afterResume.Revision);
            var finalLesson = Assert.Single(BlueprintHistory.Read(afterResume.History, afterResume.Revision)[^1].Lessons!);
            var finalBlock = Assert.Single(finalLesson.Blocks);
            Assert.Equal(RecoverySourceText, finalBlock.Text);
            var finalClaim = Assert.Single(BlueprintBook.ClaimsForReview(finalLesson));
            Assert.Equal("VERIFIED", finalClaim.MachineResult);
            Assert.True(AcademicAutoValidator.ValidRecord(finalClaim));
            Assert.True(AcademicAutoValidator.BoundTo(finalLesson, finalBlock, finalClaim));
            var finalManifest = Assert.IsType<SourceCoverageManifest>(finalLesson.SourceManifest);
            var finalObligation = Assert.Single(finalManifest.Items);
            Assert.True(finalObligation.MachineVerification?.Valid(finalObligation.RawText, [finalLesson]));
            Assert.Equal(coverageCallsBeforeResume, verifier.CoverageBookRevisions.Count);
            Assert.Contains(1, verifier.CoverageBookRevisions);
            Assert.DoesNotContain(2, verifier.CoverageBookRevisions);

            var finalJob = Assert.Single(await qa.Staging.ListJobsAsync(default),
                candidate => candidate.CurriculumVersionId == flowId && candidate.AcademicValidationBaseRevision == 1);
            Assert.Equal("COMPLETED", finalJob.Status);
            Assert.Equal("ATTEMPTED", finalJob.AcademicValidationStatus);
            Assert.Null(finalJob.AcademicRecoveryCheckpoint);

            var finalFixture = await ReadRecoveryFixtureAsync(fixtureUrl!);
            Assert.Equal(2, finalFixture.GetProperty("book_revision").GetInt32());
            Assert.Equal(1, finalFixture.GetProperty("generation_calls").GetInt32());
            Assert.Single(finalFixture.GetProperty("operations").EnumerateArray());
            Assert.Equal(RecoverySourceText,
                finalFixture.GetProperty("block_payload").GetProperty("body").GetString());
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    private static async Task<JsonElement> ReadRecoveryFixtureAsync(string fixtureUrl)
    {
        using var client = new HttpClient();
        return await client.GetFromJsonAsync<JsonElement>(fixtureUrl.TrimEnd('/') + "/__fixture/state");
    }

    private static async Task<RecoveryFlowRow> ReadRecoveryFlowAsync(string connectionString, Guid flowId)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Revision, History, ApprovedAt, PublishedAt FROM dbo.academic_flows WHERE Id=@id";
        command.Parameters.AddWithValue("@id", flowId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return new RecoveryFlowRow(reader.GetInt32(0), reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetDateTime(2),
            reader.IsDBNull(3) ? null : reader.GetDateTime(3));
    }

    private sealed record RecoveryFlowRow(int Revision, string History, DateTime? ApprovedAt, DateTime? PublishedAt);

    [ReviewQaFact]
    [Trait("Category", "ReviewQa")]
    public async Task ReviewQaAcademicValidationResumePersistsSafelyInMainDatabase()
    {
        var handler = new FakeVerifierHandler();
        const string keyName = "TPAI_REVIEW_QA_VERIFIER_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            await using var qa = new SqlBlueprintHarness(GetRequiredReviewQaConnectionString());
            var validator = new AcademicAutoValidator(new FakeVerifierFactory(handler), new NineRouterOptions
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName, TimeoutSeconds = 30
            });
            await qa.InitializeAsync(validatorOverride: validator);

            var flowA = await qa.CreateResumeQaFlowAsync("A");
            var pathA = $"/api/academic/flow/{flowA}/academic-validation/resume";
            var bodyA = new { revision = 1, idempotencyKey = "qa-resume-a" };
            var concurrent = await Task.WhenAll(
                qa.Client.PostAsJsonAsync(pathA, bodyA),
                qa.Client.PostAsJsonAsync(pathA, bodyA));
            Assert.Contains(concurrent, r => r.StatusCode == HttpStatusCode.OK);
            Assert.All(concurrent, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict));

            var replayA = await qa.Client.PostAsJsonAsync(pathA, bodyA);
            Assert.Equal(HttpStatusCode.OK, replayA.StatusCode);
            var replayAJson = await replayA.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(2, replayAJson.GetProperty("revision").GetInt32());
            Assert.True(replayAJson.GetProperty("idempotentReplay").GetBoolean());
            Assert.Equal("ATTEMPTED", replayAJson.GetProperty("academicValidationStatus").GetString());
            var flowAJson = await qa.Client.GetFromJsonAsync<JsonElement>($"/api/academic/flow/{flowA}");
            Assert.Equal(2, flowAJson.GetProperty("revision").GetInt32());
            Assert.Equal(2, flowAJson.GetProperty("history").GetArrayLength());
            Assert.Equal(2, flowAJson.GetProperty("review").GetProperty("claimAutoChecked").GetInt32());

            var stale = await qa.Client.PostAsJsonAsync(pathA, new { revision = 1, idempotencyKey = "qa-resume-a-stale" });
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

            using var unauthorizedRequest = new HttpRequestMessage(HttpMethod.Post, pathA);
            unauthorizedRequest.Headers.Authorization = qa.AsManager(Guid.NewGuid());
            unauthorizedRequest.Content = JsonContent.Create(new { revision = 2, idempotencyKey = "qa-resume-a-unauth" });
            Assert.Equal(HttpStatusCode.Unauthorized, (await qa.Client.SendAsync(unauthorizedRequest)).StatusCode);

            var flowC = await qa.CreateResumeQaFlowAsync("C");
            var pathC = $"/api/academic/flow/{flowC}/academic-validation/resume";
            var firstBefore = handler.ClaimCalls.GetValueOrDefault("first");
            var secondBefore = handler.ClaimCalls.GetValueOrDefault("second");
            handler.Mode = "timeout-second";
            var firstC = await qa.Client.PostAsJsonAsync(pathC, new { revision = 1, idempotencyKey = "qa-resume-c-1" });
            Assert.Equal(HttpStatusCode.OK, firstC.StatusCode);
            var firstCJson = await firstC.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(2, firstCJson.GetProperty("revision").GetInt32());
            Assert.Equal("TECHNICAL_PENDING", firstCJson.GetProperty("academicValidationStatus").GetString());
            var flowCJson = await qa.Client.GetFromJsonAsync<JsonElement>($"/api/academic/flow/{flowC}");
            Assert.Equal(1, flowCJson.GetProperty("review").GetProperty("claimAutoChecked").GetInt32());
            Assert.Contains(
                flowCJson.GetProperty("review").GetProperty("technicalFailures").EnumerateArray().Select(x => x.GetString()),
                diagnostic => diagnostic?.Contains("verifier timed out", StringComparison.Ordinal) == true);
            Assert.Equal(firstBefore + 1, handler.ClaimCalls.GetValueOrDefault("first"));
            Assert.Equal(secondBefore + 1, handler.ClaimCalls.GetValueOrDefault("second"));

            handler.Mode = "supported";
            var secondC = await qa.Client.PostAsJsonAsync(pathC, new { revision = 2, idempotencyKey = "qa-resume-c-2" });
            Assert.Equal(HttpStatusCode.OK, secondC.StatusCode);
            var secondCJson = await secondC.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(3, secondCJson.GetProperty("revision").GetInt32());
            Assert.Equal("ATTEMPTED", secondCJson.GetProperty("academicValidationStatus").GetString());
            Assert.Equal(firstBefore + 1, handler.ClaimCalls.GetValueOrDefault("first"));
            Assert.Equal(secondBefore + 2, handler.ClaimCalls.GetValueOrDefault("second"));

            var flowD = await qa.CreateResumeQaFlowAsync("D");
            var pathD = $"/api/academic/flow/{flowD}/academic-validation/resume";
            var bodyD = new { revision = 1, idempotencyKey = "qa-resume-d" };
            Assert.Equal(HttpStatusCode.OK, (await qa.Client.PostAsJsonAsync(pathD, bodyD)).StatusCode);
            var jobs = await qa.Staging.ListJobsAsync(default);
            var jobD = Assert.Single(jobs, j => j.CurriculumVersionId == flowD &&
                j.AcademicValidationBaseRevision == 1 && j.Status == "COMPLETED");
            var persistedCheckpoint = jobD.AcademicValidationCheckpointLessons!.ToArray();
            jobD.Status = "RUNNING";
            jobD.AcademicValidationResultRevision = null;
            jobD.AcademicValidationCheckpointLessons![0] = jobD.AcademicValidationCheckpointLessons[0] with
            {
                AutomaticValidationDiagnostics = ["b-first: verifier timed out"]
            };
            await qa.Staging.SaveJobAsync(jobD, default);
            var unprovenReplay = await qa.Client.PostAsJsonAsync(pathD, bodyD);
            Assert.Equal(HttpStatusCode.Conflict, unprovenReplay.StatusCode);
            var unchangedD = await qa.Client.GetFromJsonAsync<JsonElement>($"/api/academic/flow/{flowD}");
            Assert.Equal(2, unchangedD.GetProperty("revision").GetInt32());

            jobD.AcademicValidationCheckpointLessons = persistedCheckpoint;
            await qa.Staging.SaveJobAsync(jobD, default);
            var replayD = await qa.Client.PostAsJsonAsync(pathD, bodyD);
            Assert.Equal(HttpStatusCode.OK, replayD.StatusCode);
            var replayDJson = await replayD.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(2, replayDJson.GetProperty("revision").GetInt32());
            Assert.True(replayDJson.GetProperty("idempotentReplay").GetBoolean());
            var flowDJson2 = await qa.Client.GetFromJsonAsync<JsonElement>($"/api/academic/flow/{flowD}");
            Assert.Equal(2, flowDJson2.GetProperty("revision").GetInt32());
            Assert.Equal(2, flowDJson2.GetProperty("history").GetArrayLength());

            await qa.SetFlowApprovedAtDirectInSqlAsync(flowA, DateTime.UtcNow);
            var approved = await qa.Client.PostAsJsonAsync(pathA, new { revision = 2, idempotencyKey = "qa-resume-a-approved" });
            Assert.Equal(HttpStatusCode.Conflict, approved.StatusCode);
        }
        finally
        {
            handler.Mode = "supported";
            Environment.SetEnvironmentVariable(keyName, null);
        }
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task SqlHttpMockBookFromStageToPublishedAndOriginalJob()
    {
        var books = new NativeDeepTutorTests.Books("");
        await using var qa = new SqlBlueprintHarness(GetRequiredLocalDbCrudConnectionString());
        await qa.InitializeAsync(books);
        var id = await qa.CreateMathFlowAsync();
        var http = qa.Client;
        var path = $"/api/academic/flow/{id}";
        async Task<BlueprintLesson> Current()
        {
            var data = await http.GetFromJsonAsync<JsonElement>(path);
            var rev = data.GetProperty("revision").GetInt32();
            return data.GetProperty("history")[rev-1].GetProperty("lessons")[0]
                .Deserialize<BlueprintLesson>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        }
        var pdf = MathSample();
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pdf)).ToLowerInvariant();
        Assert.Equal("e51a42bba0a222527e0398bffaf9d3d67855a7dbed32466a4bf4d9870a015cc2",hash);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(id.ToString()), "flowId");
        form.Add(new ByteArrayContent(pdf) { Headers = { ContentType = new("application/pdf") } }, "file", "math.pdf");
        var upload = await http.PostAsync("/api/academic/sources/stage",form);
        upload.EnsureSuccessStatusCode();
        var source = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        books.KnowledgeBase = $"tpai-{source:N}";
        for (var i=0;i<2;i++)
            Assert.Equal(HttpStatusCode.OK,(await http.PostAsync($"/api/academic/sources/{source}/index",null)).StatusCode);
        Assert.Equal(1,books.Uploads);
        var generate = new BlueprintEdit(0,source,null,null,null);
        Assert.Equal(HttpStatusCode.OK,(await http.PostAsJsonAsync(path+"/revisions",generate)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await http.PostAsJsonAsync(path+"/revisions",generate)).StatusCode);
        Assert.Equal(1,books.Created);
        var original = await Current();
        var job = Assert.Single(await qa.Staging.ListJobsAsync(default));
        Assert.Equal((job.Id,hash,"pg_a","bk_a"),(original.GenerationJobId!.Value,original.Hash,original.Page,original.Book));
        Assert.DoesNotContain(original.Quality!.Issues,i => i.Code=="CHART");
        var reviews = BlueprintBook.CitationsForReview(original).Select(c =>
            new BlueprintFlow.CitationReviewDecision(original.Id,c.Text,"ACCEPTED_UNRESOLVED",null,"QA synthetic example")).ToArray();
        await qa.PostReviewCitationsAsync(id,1,reviews);
        var edited = original with { Blocks = [original.Blocks[0] with { EditedText=original.Body+" QA edit" }, original.Blocks[1]] };
        Assert.Equal(HttpStatusCode.OK,(await http.PostAsJsonAsync(path+"/revisions",new BlueprintEdit(1,source,null,null,[edited]))).StatusCode);
        var changed = await Current();
        Assert.All(changed.CitationReviews!, c => Assert.Equal("UNVERIFIED",c.Status));
        // Generic ReviewNote must not bypass unresolved claims.
        Assert.Equal(HttpStatusCode.UnprocessableEntity,(await http.PostAsJsonAsync(path+"/revisions",new BlueprintEdit(2,source,null,null,
            [changed with { ReviewNote="QA checked points and math" }]))).StatusCode);
        // Unauthorized (unknown manager user) exception review must be rejected.
        using (var otherMgr = new HttpRequestMessage(HttpMethod.Post, path + "/exceptions/review"))
        {
            otherMgr.Headers.Authorization = qa.AsManager(Guid.NewGuid());
            otherMgr.Content = JsonContent.Create(new BlueprintFlow.ExceptionReviewRequest(2, changed.Id, "CLAIM",
                changed.Blocks[0].Id, null, "ACCEPT", "math.pdf", "1", "Toan 9 - Parabol y = x^2: x = -2, 0, 2; y = 4, 0, 4.", null, "unauthorized"));
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(otherMgr)).StatusCode);
        }
        // Authorized manager accepts each unresolved claim as HUMAN_EXCEPTION (preserving machine result != VERIFIED).
        foreach (var cl in BlueprintBook.ClaimsForReview(changed))
        {
            var excResp = await http.PostAsJsonAsync(path + "/exceptions/review",
                new BlueprintFlow.ExceptionReviewRequest(2, changed.Id, "CLAIM", cl.BlockId, null, "ACCEPT",
                    "math.pdf", "1", "Toan 9 - Parabol y = x^2: x = -2, 0, 2; y = 4, 0, 4.", null, "QA checked points and math against PDF page 1."));
            Assert.Equal(HttpStatusCode.OK, excResp.StatusCode);
        }
        changed = await Current();
        Assert.All(BlueprintBook.ClaimsForReview(changed), c =>
        {
            Assert.Equal("HUMAN_EXCEPTION", c.VerificationStatus);
            Assert.NotEqual("VERIFIED", c.MachineResult);
            Assert.NotNull(c.ReviewedBy);
            Assert.NotNull(c.ReviewedAt);
        });
        Assert.Equal(HttpStatusCode.OK,(await http.PostAsJsonAsync(path+"/revisions",new BlueprintEdit(2,source,null,null,
            [changed with { ReviewNote="QA checked points and math" }]))).StatusCode);
        var verifiedReviews = BlueprintBook.CitationsForReview(changed).Select(c =>
            new BlueprintFlow.CitationReviewDecision(changed.Id,c.Text,"VERIFIED","https://example.edu.vn/math#1","QA verified source citation")).ToArray();
        await qa.PostReviewCitationsAsync(id,3,verifiedReviews);
        await qa.PostReviewRuleSourceAsync(id,3);
        // MathSample PDF contains only one equation line (no EXERCISE/ANSWER/OBJECTIVE/EXAMPLE obligations),
        // so RequireCoverage must still fail closed at approve without fabricating coverage verification.
        var approveResp = await http.PostAsJsonAsync(path+"/approve",new BlueprintFlow.Decision(3,10));
        var approveBody = await approveResp.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, approveResp.StatusCode);
        Assert.Contains("PDF", approveBody, StringComparison.OrdinalIgnoreCase);
        var snapshot = Assert.Single((await http.GetFromJsonAsync<LessonDraftItem[]>($"/api/academic/generation-jobs/{job.Id}/lesson-drafts"))!);
        Assert.Equal("DRAFT",snapshot.ApprovalStatus);
        Assert.DoesNotContain("QA edit",snapshot.ContentJson);
        using (var doc = JsonDocument.Parse(snapshot.ContentJson!))
        {
            var provenance = doc.RootElement.GetProperty("provenance");
            Assert.Equal(job.Id,provenance.GetProperty("generationJobId").GetGuid());
            Assert.Equal(hash,provenance.GetProperty("sha256").GetString());
            Assert.Equal(2,doc.RootElement.GetProperty("blocks").GetArrayLength());
        }
    }

    private static string GetRequiredLocalDbCrudConnectionString()
    {
        Assert.Equal("1", Environment.GetEnvironmentVariable("TPAI_RUN_SQLSERVER_CRUD"));
        var cs = Environment.GetEnvironmentVariable("TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING");
        Assert.False(string.IsNullOrWhiteSpace(cs));
        return cs!;
    }

    private sealed record SqlLessonRow(
        Guid CurriculumUnitId,
        Guid? SourceMaterialId,
        string ApprovalStatus,
        Guid? ApprovedBy,
        DateTime? ApprovedAt,
        string ContentJson);

    private sealed record SqlPublicationState(
        string CurriculumStatus,
        string RuleSetStatus,
        Dictionary<Guid, DateTime?> FlowPublishedAt);

    private sealed record SubjectFlowSetup(Guid Id, BlueprintLesson[] Lessons, Guid ComponentId, Guid CurriculumId);

    private class FakeVerifierHandler : HttpMessageHandler
    {
        public string Mode = "supported";
        public Dictionary<string, int> ClaimCalls { get; } = new(StringComparer.Ordinal);
        private readonly object gate = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = await request.Content!.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var messages = doc.RootElement.GetProperty("messages").EnumerateArray().ToArray();
            using var input = JsonDocument.Parse(messages[^1].GetProperty("content").GetString()!);
            var root = input.RootElement;
            var task = root.GetProperty("task").GetString();
            var first = root.GetProperty("source")[0];
            var itemId = first.GetProperty("itemId").GetString()!;
            var page = first.GetProperty("pdfPage").GetInt32();
            object verdict;
            if (task == "claim")
            {
                var claimText = root.GetProperty("claim").ValueKind == JsonValueKind.String
                    ? root.GetProperty("claim").GetString() ?? ""
                    : root.GetProperty("payload").GetRawText();
                var key = claimText.Contains("QA-FIRST", StringComparison.Ordinal) ? "first"
                    : claimText.Contains("QA-SECOND", StringComparison.Ordinal) ? "second" : "other";
                lock (gate) { ClaimCalls[key] = ClaimCalls.GetValueOrDefault(key) + 1; }
                if (Mode == "timeout-second" && key == "second") throw new TaskCanceledException("fixture timeout");
                verdict = new
                {
                    outcome = "supported", origin = "SOURCE_PARAPHRASED", rationale = "Fixture supported.",
                    evidence = new[] { new { itemId, pdfPage = page } }
                };
            }
            else
            {
                var blockIds = root.GetProperty("blocks").EnumerateArray().Select(b => b.GetProperty("id").GetString()!).ToArray();
                verdict = new
                {
                    outcome = "supported", origin = "SOURCE_PARAPHRASED", rationale = "Fixture coverage supported.",
                    evidence = new[] { new { itemId, pdfPage = page } }, blockIds
                };
            }
            var content = JsonSerializer.Serialize(verdict, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var reply = JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } });
            return new(HttpStatusCode.OK) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class RecoveryVerifierHandler(string fixtureUrl) : FakeVerifierHandler
    {
        private readonly HttpClient _fixtureClient = new();
        public List<int> CoverageBookRevisions { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var messages = doc.RootElement.GetProperty("messages").EnumerateArray().ToArray();
            using var input = JsonDocument.Parse(messages[^1].GetProperty("content").GetString()!);
            var root = input.RootElement;
            var task = root.GetProperty("task").GetString();
            var first = root.GetProperty("source")[0];
            var itemId = first.GetProperty("itemId").GetString()!;
            var page = first.GetProperty("pdfPage").GetInt32();
            object verdict;
            if (task == "claim")
            {
                var claimText = root.TryGetProperty("claim", out var claim) && claim.ValueKind == JsonValueKind.String
                    ? claim.GetString() ?? ""
                    : root.GetProperty("payload").GetProperty("body").GetString() ?? "";
                var incorrect = claimText.Contains("1918", StringComparison.Ordinal);
                verdict = new
                {
                    outcome = incorrect ? "contradicted" : "supported",
                    origin = "SOURCE_PARAPHRASED",
                    rationale = incorrect ? "The source gives 1919, not 1918." : "The source supports the corrected date.",
                    evidence = new[] { new { itemId, pdfPage = page } }
                };
            }
            else
            {
                using var state = await _fixtureClient.GetAsync(
                    fixtureUrl.TrimEnd('/') + "/__fixture/state", ct);
                state.EnsureSuccessStatusCode();
                using var fixture = JsonDocument.Parse(await state.Content.ReadAsStringAsync(ct));
                CoverageBookRevisions.Add(fixture.RootElement.GetProperty("book_revision").GetInt32());
                var blockIds = root.GetProperty("blocks").EnumerateArray()
                    .Select(block => block.GetProperty("id").GetString()!).ToArray();
                verdict = new
                {
                    outcome = "supported",
                    origin = "SOURCE_PARAPHRASED",
                    rationale = "The corrected block teaches the source obligation.",
                    evidence = new[] { new { itemId, pdfPage = page } },
                    blockIds
                };
            }

            var content = JsonSerializer.Serialize(verdict, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var reply = JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } });
            return new(HttpStatusCode.OK) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FailAcademicHistoryWriteOnceInterceptor : DbCommandInterceptor
    {
        private int _injected;
        public bool Injected => Volatile.Read(ref _injected) == 1;

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE dbo.academic_flows SET History=", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.CompareExchange(ref _injected, 1, 0) == 0)
                throw new DbUpdateException("Injected SQL checkpoint interruption after DeepTutor commit.");
            return ValueTask.FromResult(result);
        }
    }

    private sealed class MutatingHistoryVerifier(string connectionString) : FakeVerifierHandler
    {
        public Guid FlowId { get; set; }
        public bool Mutated { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (!Mutated)
            {
                await using var connection = new SqlConnection(connectionString);
                await connection.OpenAsync(ct);
                await using var command = connection.CreateCommand();
                command.CommandText = "UPDATE dbo.academic_flows SET History=STUFF(History,CHARINDEX(N'QA-FIRST-Cas',History),1,N'q') WHERE Id=@id AND Revision=1 AND CHARINDEX(N'QA-FIRST-Cas',History)>0";
                command.Parameters.AddWithValue("@id", FlowId);
                Assert.Equal(1, await command.ExecuteNonQueryAsync(ct));
                Mutated = true;
            }
            return await base.SendAsync(request, ct);
        }
    }

    private sealed class FakeVerifierFactory(FakeVerifierHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
    }

    private sealed class SqlBlueprintHarness(string connectionString) : IAsyncDisposable
    {
        private readonly string _stagingRoot = Path.Combine(Path.GetTempPath(), "tpai-citation-sync-" + Guid.NewGuid().ToString("N"));
        private readonly List<Guid> _flowIds = [];
        private readonly List<Guid> _lessonIds = [];
        private readonly List<string> _subjectNames = [];
        private readonly DbContextOptions<ExamReadinessDbContext> _examOptions =
            new DbContextOptionsBuilder<ExamReadinessDbContext>().UseSqlServer(connectionString).Options;

        private WebApplication? _app;
        private HttpClient? _http;
        private Guid _schoolId;
        private Guid _ruleSetId;
        private Guid _trackId;
        private string _trackName = "";

        public HttpClient Client => _http!;
        public SourceStagingService Staging => _app!.Services.GetRequiredService<SourceStagingService>();
        public SourceStagingService ReopenStagingStore() =>
            new(new AcademicStagingOptions { RootPath = _stagingRoot, MaxFileBytes = 10485760 });
        public AuthenticationHeaderValue AsManager(Guid id)
        {
            var tokens = _app!.Services.GetRequiredService<SignedTokenService>();
            return new("Bearer", tokens.Issue(id, "test@example.local", ["ACADEMIC_MANAGER"], TimeSpan.FromMinutes(5)).Token);
        }

        public string Suffix { get; } = Guid.NewGuid().ToString("N")[..8];
        public Guid UserId { get; private set; }
        public IReadOnlyCollection<Guid> AllLessonIds => _lessonIds;

        private async Task<Guid> EnsureSubjectRowAsync(string subjectName)
        {
            await using var learning = new LearningDbContext(
                new DbContextOptionsBuilder<LearningDbContext>().UseSqlServer(connectionString).Options);
            var subjectRow = await learning.Subjects.SingleOrDefaultAsync(s => s.Name == subjectName);
            if (subjectRow is null)
            {
                subjectRow = new Subject { Id = Guid.NewGuid(), Code = $"SB-{Guid.NewGuid():N}"[..20], Name = subjectName, IsActive = true };
                learning.Subjects.Add(subjectRow);
                await learning.SaveChangesAsync();
            }
            return subjectRow.Id;
        }

        private async Task<(Guid ComponentId, Guid CurriculumId)> EnsureCanonicalPrerequisitesAsync(string subjectName, Guid subjectId, Guid? trackId = null)
        {
            var effectiveTrackId = trackId ?? _trackId;
            await using var exam = new ExamReadinessDbContext(_examOptions);
            var componentCode = $"C{subjectId:N}"[..20];
            var component = await exam.ExamComponents.FirstOrDefaultAsync(c => c.SubjectId == subjectId && c.Code == componentCode);
            if (component is null)
            {
                component = new ExamComponent
                {
                    Id = Guid.NewGuid(), Code = componentCode, Name = subjectName, SubjectId = subjectId,
                    AuthorityScope = "PROVINCE", AuthorityName = "SỞ GDĐT TEST", ExamType = "COMMON", ExamVersion = "2027",
                    MaxScore = 10m, IsActive = true
                };
                exam.ExamComponents.Add(component);
                await exam.SaveChangesAsync();
            }
            if (!await exam.ExamTrackComponents.AnyAsync(x => x.ExamTrackId == effectiveTrackId && x.ExamComponentId == component.Id))
            {
                var displayOrder = await exam.ExamTrackComponents.Where(x => x.ExamTrackId == effectiveTrackId).Select(x => (int?)x.DisplayOrder).MaxAsync() ?? 0;
                exam.ExamTrackComponents.Add(new ExamTrackComponent
                {
                    Id = Guid.NewGuid(), ExamTrackId = effectiveTrackId, ExamComponentId = component.Id,
                    Weight = 1m, IsRequired = true, DisplayOrder = displayOrder + 1, IsActive = true, CreatedAt = DateTime.UtcNow
                });
                await exam.SaveChangesAsync();
            }
            var curriculum = await (from link in exam.ExamComponentCurricula
                                    join version in exam.CurriculumVersions on link.CurriculumVersionId equals version.Id
                                    where link.ExamComponentId == component.Id && link.IsActive
                                    orderby link.IsPrimary descending, version.VersionNo descending
                                    select version).FirstOrDefaultAsync();
            if (curriculum is null)
            {
                var curriculumId = Guid.NewGuid();
                curriculum = new CurriculumVersion
                {
                    Id = curriculumId, Code = $"CT-{curriculumId:N}"[..20], Name = $"Chương trình {subjectName}",
                    VersionNo = 1, Status = "DRAFT", CreatedBy = UserId, CreatedAt = DateTime.UtcNow
                };
                exam.CurriculumVersions.Add(curriculum);
                exam.ExamComponentCurricula.Add(new ExamComponentCurriculum
                {
                    Id = Guid.NewGuid(), ExamComponentId = component.Id, CurriculumVersionId = curriculum.Id,
                    IsPrimary = true, IsActive = true, CreatedAt = DateTime.UtcNow
                });
                await exam.SaveChangesAsync();
            }
            return (component.Id, curriculum.Id);
        }

        public async Task<(Guid TrackId, string TrackCode)> CreateSequentialTrackAsync()
        {
            await using var exam = new ExamReadinessDbContext(_examOptions);
            var now = DateTime.UtcNow;
            var school = await exam.Schools.AsNoTracking().SingleAsync(s => s.Id == _schoolId);
            var ruleSet = new AdmissionRuleSet
            {
                Id = Guid.NewGuid(), Code = $"RS2-{Suffix}", Name = $"Kỳ thi Vật lí {Suffix}", VersionNo = 1,
                AcademicYear = 2027, ScopeType = "SCHOOL", TargetSchoolName = school.Name, ProvinceCode = school.ProvinceCode,
                SourceReference = "Quyết định 123/QĐ-SGDĐT", Status = "DRAFT", IsPilot = false, CreatedAt = now
            };
            exam.AdmissionRuleSets.Add(ruleSet);
            await exam.SaveChangesAsync();
            var track = new ExamTrack
            {
                Id = Guid.NewGuid(), RuleSetId = ruleSet.Id, Code = ruleSet.Code, Name = ruleSet.Name,
                IsActive = true, CreatedAt = now
            };
            exam.ExamTracks.Add(track);
            await exam.SaveChangesAsync();
            exam.SchoolExamOfferings.Add(new SchoolExamOffering
            {
                Id = Guid.NewGuid(), SchoolId = _schoolId, ExamTrackId = track.Id, IsActive = true, CreatedAt = now
            });
            await exam.SaveChangesAsync();
            return (track.Id, track.Code);
        }

        public async Task<Guid> CreateSecondSchoolAsync(Guid trackId)
        {
            await using var exam = new ExamReadinessDbContext(_examOptions);
            var now = DateTime.UtcNow;
            var school = new School
            {
                Id = Guid.NewGuid(), Code = $"SCH2-{Suffix}", Name = $"Trường Test Hai {Suffix}", ProvinceCode = "01",
                Address = "Hà Nội", SchoolType = "GENERAL", IsActive = true, CreatedAt = now, UpdatedAt = now
            };
            exam.Schools.Add(school);
            await exam.SaveChangesAsync();
            exam.SchoolExamOfferings.Add(new SchoolExamOffering
            {
                Id = Guid.NewGuid(), SchoolId = school.Id, ExamTrackId = trackId, IsActive = true, CreatedAt = now
            });
            await exam.SaveChangesAsync();
            return school.Id;
        }

        public async Task<(Guid ComponentId, Guid CurriculumId)> LinkSubjectToTrackAsync(string subjectName, Guid trackId)
        {
            var subjectId = await EnsureSubjectRowAsync(subjectName);
            _subjectNames.Add(subjectName);
            return await EnsureCanonicalPrerequisitesAsync(subjectName, subjectId, trackId);
        }

        public async Task SetTrackComponentFlagsAsync(Guid trackId, Guid componentId, bool? isRequired = null, bool? isActive = null)
        {
            await using var exam = new ExamReadinessDbContext(_examOptions);
            var link = await exam.ExamTrackComponents.SingleAsync(x => x.ExamTrackId == trackId && x.ExamComponentId == componentId);
            if (isRequired is not null) link.IsRequired = isRequired.Value;
            if (isActive is not null) link.IsActive = isActive.Value;
            await exam.SaveChangesAsync();
        }

        public async Task<(string Status, DateTime? PublishedAt)> ReadCurriculumStateAsync(Guid curriculumId)
        {
            await using var exam = new ExamReadinessDbContext(_examOptions);
            var curriculum = await exam.CurriculumVersions.AsNoTracking().SingleAsync(c => c.Id == curriculumId);
            return (curriculum.Status, curriculum.PublishedAt);
        }

        public async Task<int> CountLessonContentsForCurriculumAsync(Guid curriculumId)
        {
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(*)
                FROM dbo.lesson_contents lc
                JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id
                WHERE cu.curriculum_version_id = @cid
                """;
            cmd.Parameters.AddWithValue("@cid", curriculumId);
            return (int)(await cmd.ExecuteScalarAsync())!;
        }

        public async Task<int> CountFlowsForTrackAsync(Guid trackId)
        {
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM dbo.academic_flows WHERE TrackId = @tid";
            cmd.Parameters.AddWithValue("@tid", trackId);
            return (int)(await cmd.ExecuteScalarAsync())!;
        }

        public async Task<Guid> CreateMathFlowAsync(string reference = "Quyết định 123/QĐ-SGDĐT")
        {
            var subject = $"Toán_{Suffix}";
            var subjectId = await EnsureSubjectRowAsync(subject);
            var (componentId, curriculumId) = await EnsureCanonicalPrerequisitesAsync(subject, subjectId);
            var response = await Client.PostAsJsonAsync("/api/academic/flow/",
                new BlueprintFlow.Setup(_schoolId.ToString(),"","","","","",_trackName,
                    2027,reference,subject,9,_trackId,componentId,curriculumId));
            response.EnsureSuccessStatusCode();
            var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            _flowIds.Add(id);
            _subjectNames.Add(subject);
            return id;
        }

        public async Task InitializeAsync(
            NativeDeepTutorTests.Books? mock = null,
            AcademicAutoValidator? validatorOverride = null,
            string? deepTutorBaseUrl = null,
            DbCommandInterceptor? commandInterceptor = null)
        {
            var values = new Dictionary<string, string?>
            {
                ["AcademicStaging:RootPath"] = _stagingRoot,
                ["AcademicStaging:MaxFileBytes"] = "10485760"
            };
            if (deepTutorBaseUrl is not null) values["DeepTutor:BaseUrl"] = deepTutorBaseUrl;
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(values)
                .Build();

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddSingleton(_ => new SignedTokenService("test-signing-key-that-is-long-enough-for-hmac-0123456789"));
            builder.Services.AddSingleton(new AcademicAuthOptions());
            builder.Services.AddLearningModule(connectionString);
            builder.Services.AddExamReadinessModule(connectionString, config);
            builder.Services.AddCommerceSchedulingModule(connectionString);
            builder.Services.AddPlatformWorkspacesModule(connectionString);
            if (commandInterceptor is not null)
                builder.Services.AddScoped<ExamReadinessDbContext>(_ =>
                    new ExamReadinessDbContext(new DbContextOptionsBuilder<ExamReadinessDbContext>()
                        .UseSqlServer(connectionString)
                        .AddInterceptors(commandInterceptor)
                        .Options));

            if (validatorOverride != null)
                builder.Services.AddSingleton(validatorOverride);

            if (mock != null)
            {
                var adapter = new DeepTutorClient(new HttpClient(mock), new DeepTutorOptions
                    { BaseUrl="http://deeptutor.test", UsernameEnv="TPAI_TEST_UNUSED", PasswordEnv="TPAI_TEST_UNUSED" });
                builder.Services.AddSingleton<IAcademicSourceIngestionPort>(adapter);
                builder.Services.AddSingleton<IAcademicContentGenerationPort>(adapter);
            }
            _app = builder.Build();
            _app.MapAcademicEndpoints();
            _app.MapAcademicCurriculumEndpoints();
            await _app.StartAsync();

            var baseAddress = _app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!.Addresses.First();
            _http = new HttpClient { BaseAddress = new Uri(baseAddress) };

            await using var scope = _app.Services.CreateAsyncScope();
            var platform = scope.ServiceProvider.GetRequiredService<PlatformWorkspacesDbContext>();
            var tokens = scope.ServiceProvider.GetRequiredService<SignedTokenService>();

            var managerRole = await platform.Roles.SingleAsync(r => r.Code == "ACADEMIC_MANAGER");
            var user = new User
            {
                Id = Guid.NewGuid(),
                Email = $"cit-sync-{Suffix}@example.local",
                PasswordHash = "pbkdf2$1$c2FsdA==$aGFzaA==",
                FullName = "Citation Sync Test Manager",
                AccountStatus = "ACTIVE",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            platform.Users.Add(user);
            await platform.SaveChangesAsync();
            UserId = user.Id;

            platform.UserRoles.Add(new UserRole
            {
                UserId = user.Id,
                RoleId = managerRole.Id,
                AssignedAt = DateTime.UtcNow
            });
            await platform.SaveChangesAsync();

            var (jwt, _) = tokens.Issue(user.Id, user.Email!, ["ACADEMIC_MANAGER"], TimeSpan.FromMinutes(15));
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);

            await using var exam = new ExamReadinessDbContext(_examOptions);
            var now = DateTime.UtcNow;
            var school = new School
            {
                Id = Guid.NewGuid(),
                Code = $"SCH-{Suffix}",
                Name = $"Trường Test {Suffix}",
                ProvinceCode = "01",
                Address = "Hà Nội",
                SchoolType = "GENERAL",
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            };
            var ruleSet = new AdmissionRuleSet
            {
                Id = Guid.NewGuid(),
                Code = $"RS-{Suffix}",
                Name = $"Kỳ thi Test {Suffix}",
                VersionNo = 1,
                AcademicYear = 2027,
                ScopeType = "SCHOOL",
                TargetSchoolName = school.Name,
                ProvinceCode = "01",
                SourceReference = "Quyết định 123/QĐ-SGDĐT",
                Status = "DRAFT",
                IsPilot = false,
                CreatedAt = now
            };
            var track = new ExamTrack
            {
                Id = Guid.NewGuid(),
                RuleSetId = ruleSet.Id,
                Code = ruleSet.Code,
                Name = ruleSet.Name,
                CurriculumVersionId = null,
                IsActive = true,
                CreatedAt = now
            };
            exam.Schools.Add(school);
            exam.AdmissionRuleSets.Add(ruleSet);
            await exam.SaveChangesAsync();
            exam.ExamTracks.Add(track);
            await exam.SaveChangesAsync();
            exam.SchoolExamOfferings.Add(new SchoolExamOffering
            {
                Id = Guid.NewGuid(),
                SchoolId = school.Id,
                ExamTrackId = track.Id,
                IsActive = true,
                CreatedAt = now
            });
            await exam.SaveChangesAsync();

            _schoolId = school.Id;
            _ruleSetId = ruleSet.Id;
            _trackId = track.Id;
            _trackName = track.Name;
        }

        public async Task<SubjectFlowSetup> CreateSubjectFlowAsync(
            string subject,
            (string Chapter, string Title, string Citation)[] specs, Guid? owner = null, Guid? schoolId = null, Guid? trackId = null)
        {
            var actor = owner ?? UserId;
            var flowSchoolId = schoolId ?? _schoolId;
            var flowTrackId = trackId ?? _trackId;
            var flowId = Guid.NewGuid();
            var staging = _app!.Services.GetRequiredService<SourceStagingService>();
            var sourceText = $"Nội dung tài liệu {subject} {Suffix}. Tổng quan lý thuyết cơ sở cho kiểm thử.";
            var bytes = Encoding.UTF8.GetBytes(sourceText + " " + new string('x', 120));
            var manifest = await staging.StageAsync(
                new MemoryStream(bytes),
                $"{subject}.txt",
                "text/plain",
                subject,
                "Tài liệu mẫu",
                actor,
                CancellationToken.None);
            manifest.FlowId = flowId;
            manifest.Status = "INDEXED";
            manifest.UpstreamUploadConfirmed = true;
            manifest.KnowledgeBaseName = $"tpai-{manifest.Id:N}";
            await staging.SaveAsync(manifest, CancellationToken.None);

            var sourceManifest = SourceCoverageManifest.BuildFromPages([sourceText], manifest.Sha256,
                sourceId: manifest.Id.ToString("D"), bookId: $"book-{subject}");
            var lessons = specs.Select((spec, idx) =>
            {
                var citationParts = spec.Citation.Split('•', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                return new BlueprintLesson(
                    Guid.NewGuid(),
                    $"Lĩnh vực {subject}",
                    $"Chủ đề {subject}",
                    $"Kỹ năng {subject} {idx + 1}",
                    $"Mục tiêu {subject} {idx + 1}",
                    [],
                    spec.Chapter,
                    spec.Title,
                    $"Nội dung bài học {spec.Title} thuộc môn {subject}. " + new string('a', 180),
                    false,
                    manifest.Id,
                    manifest.OriginalFileName,
                    manifest.Sha256,
                    $"book-{subject}",
                    $"page-{idx + 1}",
                    spec.Citation)
                {
                    CitationReviews = citationParts
                        .Select(text => new BlueprintCitationEvidence(text, "UNVERIFIED", null, null, null, null))
                        .ToArray(),
                    SourceManifest = sourceManifest,
                    SourceCoverageManifestHash = sourceManifest.ManifestHash,
                    SourceCoverageManifestVersion = sourceManifest.ManifestVersion,
                    SkillProposals = [new BlueprintSkillProposal($"Kỹ năng {subject} {idx + 1}", [$"Mục tiêu {subject} {idx + 1}"])]
                };
            }).ToArray();

            var prerequisiteSubjectId = await EnsureSubjectRowAsync(subject);
            var (componentId, curriculumId) = await EnsureCanonicalPrerequisitesAsync(subject, prerequisiteSubjectId, flowTrackId);
            var historyJson = JsonSerializer.Serialize(new[] { new BlueprintRevision("Khởi tạo kiểm thử", lessons) });
            await using var exam = new ExamReadinessDbContext(_examOptions);
            await exam.Database.ExecuteSqlAsync(
                $"INSERT dbo.academic_flows(Id,OwnerId,SchoolId,TrackId,ExamComponentId,CurriculumId,Subject,Grade,AcademicYear,Revision,History) VALUES({flowId},{actor},{flowSchoolId},{flowTrackId},{componentId},{curriculumId},{subject},{(byte)9},{(short)2027},{1},{historyJson})");

            await using (var learning = new LearningDbContext(
                new DbContextOptionsBuilder<LearningDbContext>().UseSqlServer(connectionString).Options))
            {
                var subjectRow = await learning.Subjects.SingleOrDefaultAsync(s => s.Name == subject);
                if (subjectRow is null)
                {
                    subjectRow = new Subject { Id = Guid.NewGuid(), Code = $"SB-{Guid.NewGuid():N}"[..20], Name = subject, IsActive = true };
                    learning.Subjects.Add(subjectRow);
                    await learning.SaveChangesAsync();
                }
                var domainName = $"Lĩnh vực {subject}";
                var domainRow = await learning.KnowledgeDomains.SingleOrDefaultAsync(d => d.SubjectId == subjectRow.Id && d.Name == domainName);
                if (domainRow is null)
                {
                    domainRow = new KnowledgeDomain { Id = Guid.NewGuid(), SubjectId = subjectRow.Id, Code = $"DM-{Guid.NewGuid():N}"[..20], Name = domainName };
                    learning.KnowledgeDomains.Add(domainRow);
                    await learning.SaveChangesAsync();
                }
                var topicName = $"Chủ đề {subject}";
                var topicRow = await learning.KnowledgeTopics.SingleOrDefaultAsync(t => t.DomainId == domainRow.Id && t.Name == topicName);
                if (topicRow is null)
                {
                    topicRow = new KnowledgeTopic { Id = Guid.NewGuid(), DomainId = domainRow.Id, Code = $"TP-{Guid.NewGuid():N}"[..20], Name = topicName };
                    learning.KnowledgeTopics.Add(topicRow);
                    await learning.SaveChangesAsync();
                }
            }

            _flowIds.Add(flowId);
            _lessonIds.AddRange(lessons.Select(l => l.Id));
            _subjectNames.Add(subject);
            return new SubjectFlowSetup(flowId, lessons, componentId, curriculumId);
        }

        public async Task<Guid> CreateResumeQaFlowAsync(string marker)
        {
            var flowId = Guid.NewGuid();
            var staging = _app!.Services.GetRequiredService<SourceStagingService>();
            const string sourceText = "The treaty was signed in 1919.";
            var bytes = Encoding.UTF8.GetBytes(sourceText + " " + new string('x', 200));
            var manifest = await staging.StageAsync(new MemoryStream(bytes),
                $"qa-resume-{marker}.txt", "text/plain", marker, "QA source", UserId, CancellationToken.None);
            manifest.FlowId = flowId;
            manifest.Status = "INDEXED";
            manifest.UpstreamUploadConfirmed = true;
            manifest.KnowledgeBaseName = $"tpai-{manifest.Id:N}";
            await staging.SaveAsync(manifest, CancellationToken.None);
            var bookId = $"bk-qa-{Suffix}-{marker}";
            var sourceManifest = SourceCoverageManifest.BuildFromPages([sourceText], manifest.Sha256,
                sourceId: manifest.Id.ToString("D"), bookId: bookId);
            BlueprintLesson Make(string suffix, string qaMarker)
            {
                var text = $"{qaMarker} The treaty dates from 1919. " +
                    string.Concat(Enumerable.Repeat("The treaty dates from 1919. ", 6));
                var block = new LessonBlock($"b-{suffix}", "text", "ready", "",
                    JsonSerializer.SerializeToElement(new { body = text }), [], text, null);
                return new BlueprintLesson(Guid.NewGuid(), "QA Domain", "QA Topic", $"QA Skill {marker}",
                    text[..80], [], $"QA Chapter {marker}", $"QA Lesson {qaMarker}", text, false,
                    manifest.Id, manifest.OriginalFileName, manifest.Sha256, bookId, $"page-{suffix}", manifest.OriginalFileName)
                {
                    Blocks = [block],
                    SourceManifest = sourceManifest,
                    SourceCoverageManifestHash = sourceManifest.ManifestHash,
                    SourceCoverageManifestVersion = sourceManifest.ManifestVersion,
                    SkillProposals = [new BlueprintSkillProposal($"QA Skill {marker}", [text[..80]])],
                    Kb = manifest.KnowledgeBaseName
                };
            }
            var lessons = new[] { Make("first", $"QA-FIRST-{marker}"), Make("second", $"QA-SECOND-{marker}") };
            var subject = $"QAResume_{Suffix}_{marker}";
            var historyJson = JsonSerializer.Serialize(new[] { new BlueprintRevision("QA khởi tạo", lessons) });
            await using var exam = new ExamReadinessDbContext(_examOptions);
            await exam.Database.ExecuteSqlAsync(
                $"INSERT dbo.academic_flows(Id,OwnerId,SchoolId,TrackId,Subject,Grade,AcademicYear,Revision,History) VALUES({flowId},{UserId},{_schoolId},{_trackId},{subject},{(byte)9},{(short)2027},{1},{historyJson})");
            _flowIds.Add(flowId);
            _lessonIds.AddRange(lessons.Select(l => l.Id));
            _subjectNames.Add(subject);
            return flowId;
        }

        public async Task<Guid> CreateRecoveryQaFlowAsync(string bookId)
        {
            var flowId = Guid.NewGuid();
            var staging = _app!.Services.GetRequiredService<SourceStagingService>();
            var sourceText = RecoverySourceText;
            var originalText = RecoveryOriginalText;
            var bytes = Encoding.UTF8.GetBytes(sourceText + " " + new string('x', 200));
            var manifest = await staging.StageAsync(new MemoryStream(bytes),
                $"qa-recovery-{Suffix}.txt", "text/plain", "Recovery QA source", "Recovery fixture",
                UserId, CancellationToken.None);
            manifest.FlowId = flowId;
            manifest.Status = "INDEXED";
            manifest.UpstreamUploadConfirmed = true;
            manifest.KnowledgeBaseName = $"tpai-{manifest.Id:N}";
            await staging.SaveAsync(manifest, CancellationToken.None);

            var sourceManifest = SourceCoverageManifest.BuildFromPages([sourceText], manifest.Sha256,
                sourceId: manifest.Id.ToString("D"), bookId: bookId);
            var item = Assert.Single(sourceManifest.Items);
            var block = new LessonBlock("b-first", "text", "ready", "",
                JsonSerializer.SerializeToElement(new { body = originalText }), [], originalText, null);
            var lesson = new BlueprintLesson(
                Guid.NewGuid(), "QA Domain", "QA Topic", "QA Recovery Skill", "Verify the source-backed date.",
                [], "QA Recovery Chapter", "QA Recovery Lesson", originalText, false,
                manifest.Id, manifest.OriginalFileName, manifest.Sha256, bookId, "page-first", manifest.OriginalFileName)
            {
                Blocks = [block],
                SourceManifest = sourceManifest,
                SourceCoverageManifestHash = sourceManifest.ManifestHash,
                SourceCoverageManifestVersion = sourceManifest.ManifestVersion,
                SkillProposals = [new BlueprintSkillProposal("QA Recovery Skill", ["Verify the source-backed date."])],
                Kb = manifest.KnowledgeBaseName
            };
            var priorCoverage = new MachineCoverageVerification(
                manifest.Id,
                manifest.Sha256,
                MachineCoverageVerification.Bind(item.RawText, [lesson], ["page-first/b-first"]),
                ["page-first/b-first"],
                AcademicAutoValidator.Version + "/fixture",
                "Previously recorded block binding, deliberately rechecked after payload mutation.",
                DateTime.UtcNow);
            sourceManifest.Items = [item with { MachineVerification = priorCoverage }];
            lesson = lesson with { SourceManifest = sourceManifest };

            var subject = $"QARecovery_{Suffix}";
            var historyJson = JsonSerializer.Serialize(new[] { new BlueprintRevision("QA recovery init", [lesson]) });
            await using var exam = new ExamReadinessDbContext(_examOptions);
            await exam.Database.ExecuteSqlAsync(
                $"INSERT dbo.academic_flows(Id,OwnerId,SchoolId,TrackId,Subject,Grade,AcademicYear,Revision,History) VALUES({flowId},{UserId},{_schoolId},{_trackId},{subject},{(byte)9},{(short)2027},{1},{historyJson})");
            _flowIds.Add(flowId);
            _lessonIds.Add(lesson.Id);
            _subjectNames.Add(subject);
            return flowId;
        }

        public async Task<bool> CommitAsync(SubjectFlowSetup setup, bool publish)
        {
            await using var scope = _app!.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ExamReadinessDbContext>();
            var staging = scope.ServiceProvider.GetRequiredService<SourceStagingService>();
            var flow = await db.Database.SqlQuery<FlowRow>($"SELECT * FROM dbo.academic_flows WHERE Id={setup.Id}").SingleAsync();
            return await BlueprintApply.Commit(db, staging, flow, revision: 1, publish, maxScore: 10m, CancellationToken.None);
        }

        public async Task PostAcceptLessonClaimsAsync(Guid flowId, int revision, BlueprintLesson[] lessons)
        {
            foreach (var lesson in lessons)
            {
                foreach (var claim in BlueprintBook.ClaimsForReview(lesson))
                {
                    var srcItem = lesson.SourceManifest?.Items.FirstOrDefault();
                    var page = srcItem?.PdfPage.ToString() ?? "1";
                    var excerpt = srcItem is not null
                        ? srcItem.RawText[..Math.Min(120, srcItem.RawText.Length)]
                        : lesson.Body[..Math.Min(120, lesson.Body.Length)];
                    var resp = await _http!.PostAsJsonAsync($"/api/academic/flow/{flowId}/exceptions/review",
                        new BlueprintFlow.ExceptionReviewRequest(revision, lesson.Id, "CLAIM", claim.BlockId, null, "ACCEPT",
                            lesson.File, page, excerpt, null,
                            "QA chấp nhận ngoại lệ cho dữ liệu kiểm thử."));
                    var body = await resp.Content.ReadAsStringAsync();
                    Assert.True(resp.StatusCode == HttpStatusCode.OK, $"Expected OK accepting claim {claim.BlockId}, got {(int)resp.StatusCode}: {body}");
                }
            }
        }

        public async Task PostReviewRuleSourceAsync(Guid flowId, int revision)
        {
            var resp = await _http!.PostAsJsonAsync($"/api/academic/flow/{flowId}/rule-source/review", new
            {
                revision,
                sourceType = "OFFICIAL_DOCUMENT",
                evidence = "https://example.gov.vn/quyet-dinh-123",
                decision = "VERIFIED",
                note = "Đã đối chiếu văn bản quy chế chính thức."
            });
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }

        public async Task PostReviewCitationsAsync(Guid flowId, int revision, BlueprintFlow.CitationReviewDecision[] citations)
        {
            var resp = await _http!.PostAsJsonAsync($"/api/academic/flow/{flowId}/citations/review", new
            {
                revision,
                citations
            });
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }

        public async Task PostPublishAsync(Guid flowId, int revision)
        {
            var resp = await _http!.PostAsJsonAsync($"/api/academic/flow/{flowId}/publish", new
            {
                revision,
                maxScore = 10m
            });
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }

        public async Task UpdateLessonContentJsonDirectInSqlAsync(Guid lessonUnitId, string contentJson)
        {
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE dbo.lesson_contents SET content_json = @json WHERE curriculum_unit_id = @unitId";
            cmd.Parameters.AddWithValue("@json", contentJson);
            cmd.Parameters.AddWithValue("@unitId", lessonUnitId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        public async Task UpdateLessonSourceMaterialIdDirectInSqlAsync(Guid lessonUnitId, Guid? sourceMaterialId)
        {
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE dbo.lesson_contents SET source_material_id = @sourceId WHERE curriculum_unit_id = @unitId";
            cmd.Parameters.AddWithValue("@sourceId", (object?)sourceMaterialId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@unitId", lessonUnitId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        public async Task<BlueprintLesson[]> ReadCurrentLessonsDirectFromSqlAsync(Guid flowId, int revision)
        {
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT History FROM dbo.academic_flows WHERE Id = @id";
            cmd.Parameters.AddWithValue("@id", flowId);
            var history = (string)(await cmd.ExecuteScalarAsync())!;
            return BlueprintHistory.Read(history, revision)[^1].Lessons;
        }

        public async Task OverwriteHistoryCitationsDirectInSqlAsync(Guid flowId, BlueprintLesson[] lessons)
        {
            var historyJson = JsonSerializer.Serialize(new[] { new BlueprintRevision("Cập nhật kiểm thử", lessons) });
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE dbo.academic_flows SET History = @history WHERE Id = @id";
            cmd.Parameters.AddWithValue("@history", historyJson);
            cmd.Parameters.AddWithValue("@id", flowId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        public async Task SetFlowApprovedAtDirectInSqlAsync(Guid flowId, DateTime? approvedAt)
        {
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            Guid? existingCurriculumId;
            await using (var select = conn.CreateCommand())
            {
                select.CommandText = "SELECT CurriculumId FROM dbo.academic_flows WHERE Id = @id";
                select.Parameters.AddWithValue("@id", flowId);
                var raw = await select.ExecuteScalarAsync();
                existingCurriculumId = raw is Guid existing ? existing : null;
            }
            var curriculumId = existingCurriculumId ?? Guid.NewGuid();
            if (existingCurriculumId is null)
            {
                await using var insert = conn.CreateCommand();
                insert.CommandText = """
                    INSERT dbo.curriculum_versions(id,code,name,created_by)
                    VALUES(@cid,@code,@name,@createdBy)
                    """;
                insert.Parameters.AddWithValue("@cid", curriculumId);
                insert.Parameters.AddWithValue("@code", "QA-" + curriculumId.ToString("N")[..16]);
                insert.Parameters.AddWithValue("@name", "QA approved flow curriculum");
                insert.Parameters.AddWithValue("@createdBy", UserId);
                Assert.Equal(1, await insert.ExecuteNonQueryAsync());
            }
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE dbo.academic_flows SET ApprovedAt = @approvedAt, CurriculumId = COALESCE(CurriculumId,@cid) WHERE Id = @id";
            cmd.Parameters.AddWithValue("@approvedAt", approvedAt.HasValue ? (object)approvedAt.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("@cid", curriculumId);
            cmd.Parameters.AddWithValue("@id", flowId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        public async Task SetFlowPublishedAtDirectInSqlAsync(Guid flowId, DateTime? publishedAt)
        {
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE dbo.academic_flows SET PublishedAt = @publishedAt WHERE Id = @id";
            cmd.Parameters.AddWithValue("@publishedAt", (object?)publishedAt ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@id", flowId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        public async Task<Dictionary<Guid, SqlLessonRow>> ReadLessonRowsDirectFromSqlAsync(IReadOnlyCollection<Guid> unitIds)
        {
            var rows = new Dictionary<Guid, SqlLessonRow>();
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            foreach (var unitId in unitIds)
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    SELECT curriculum_unit_id, source_material_id, approval_status, approved_by, approved_at, content_json
                    FROM dbo.lesson_contents
                    WHERE curriculum_unit_id = @unitId
                    """;
                cmd.Parameters.AddWithValue("@unitId", unitId);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync(), $"Expected LessonContent row for unit {unitId}.");
                rows[unitId] = new SqlLessonRow(
                    reader.GetGuid(0),
                    reader.IsDBNull(1) ? null : reader.GetGuid(1),
                    reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetGuid(3),
                    reader.IsDBNull(4) ? null : reader.GetDateTime(4),
                    reader.GetString(5));
                Assert.False(await reader.ReadAsync(), $"Expected single LessonContent row for unit {unitId}.");
            }
            return rows;
        }

        public async Task<SqlPublicationState> ReadPublicationStateDirectFromSqlAsync(IReadOnlyCollection<Guid> flowIds)
        {
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();

            var curriculumId = await GetFlowCurriculumIdAsync(conn, flowIds.First());
            string curriculumStatus;
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT status FROM dbo.curriculum_versions WHERE id = @id";
                cmd.Parameters.AddWithValue("@id", curriculumId);
                curriculumStatus = (string)(await cmd.ExecuteScalarAsync())!;
            }

            string ruleSetStatus;
            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT status FROM dbo.admission_rule_sets WHERE id = @id";
                cmd.Parameters.AddWithValue("@id", _ruleSetId);
                ruleSetStatus = (string)(await cmd.ExecuteScalarAsync())!;
            }

            var flowPublished = new Dictionary<Guid, DateTime?>();
            foreach (var flowId in flowIds)
            {
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT PublishedAt FROM dbo.academic_flows WHERE Id = @id";
                cmd.Parameters.AddWithValue("@id", flowId);
                var scalar = await cmd.ExecuteScalarAsync();
                flowPublished[flowId] = scalar is null or DBNull ? null : (DateTime)scalar;
            }

            return new SqlPublicationState(curriculumStatus, ruleSetStatus, flowPublished);
        }

        public async Task<int> CountLessonContentsForCurriculumDirectFromSqlAsync()
        {
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(*)
                FROM dbo.lesson_contents lc
                JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id
                WHERE cu.curriculum_version_id IN (
                    SELECT DISTINCT CurriculumId FROM dbo.academic_flows
                    WHERE TrackId = @tid AND CurriculumId IS NOT NULL)
                """;
            cmd.Parameters.AddWithValue("@tid", _trackId);
            return (int)(await cmd.ExecuteScalarAsync())!;
        }

        public async Task<int> CountExamComponentsForTrackDirectFromSqlAsync()
        {
            await using var conn = new SqlConnection(connectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(*)
                FROM dbo.exam_track_components tc
                JOIN dbo.exam_components ec ON ec.id = tc.exam_component_id
                WHERE tc.exam_track_id = @tid AND tc.is_active = 1
                """;
            cmd.Parameters.AddWithValue("@tid", _trackId);
            return (int)(await cmd.ExecuteScalarAsync())!;
        }

        private static async Task<Guid> GetFlowCurriculumIdAsync(SqlConnection conn, Guid flowId)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT CurriculumId FROM dbo.academic_flows WHERE Id = @id";
            cmd.Parameters.AddWithValue("@id", flowId);
            return (Guid)(await cmd.ExecuteScalarAsync())!;
        }

        public async ValueTask DisposeAsync()
        {
            _http?.Dispose();
            if (_app is not null)
            {
                await _app.StopAsync();
                await _app.DisposeAsync();
            }

            try
            {
                await using var conn = new SqlConnection(connectionString);
                await conn.OpenAsync();

                var curriculumIds = new List<Guid>();
                if (_flowIds.Count > 0)
                {
                    await using var cidCmd = conn.CreateCommand();
                    cidCmd.CommandText = """
                        SELECT DISTINCT f.CurriculumId
                        FROM dbo.academic_flows f
                        WHERE f.CurriculumId IS NOT NULL
                          AND (f.TrackId = @tid OR f.SchoolId = @sid
                               OR EXISTS (SELECT 1 FROM dbo.exam_tracks et JOIN dbo.admission_rule_sets rs ON rs.id = et.rule_set_id WHERE et.id = f.TrackId AND (et.code LIKE '%' + @suffix + '%' OR rs.code LIKE '%' + @suffix + '%'))
                               OR EXISTS (SELECT 1 FROM dbo.schools s WHERE s.id = f.SchoolId AND s.code LIKE '%' + @suffix + '%'))
                        """;
                    cidCmd.Parameters.AddWithValue("@tid", _trackId);
                    cidCmd.Parameters.AddWithValue("@sid", _schoolId);
                    cidCmd.Parameters.AddWithValue("@suffix", Suffix);
                    await using var reader = await cidCmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync()) curriculumIds.Add(reader.GetGuid(0));
                }

                foreach (var curriculumId in curriculumIds)
                {
                await ExecuteCleanupAsync(conn, """
                    IF @cid IS NOT NULL
                    BEGIN
                        IF OBJECT_ID(N'dbo.interactive_activity_versions', N'U') IS NOT NULL
                            DELETE v FROM dbo.interactive_activity_versions v
                            WHERE v.activity_id IN (SELECT ia.id FROM dbo.interactive_activities ia JOIN dbo.lesson_contents lc ON lc.id = ia.lesson_content_id JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id WHERE cu.curriculum_version_id = @cid)
                               OR v.snapshot_id IN (SELECT cls.id FROM dbo.canonical_lesson_snapshots cls JOIN dbo.lesson_contents lc ON lc.id = cls.lesson_content_id JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id WHERE cu.curriculum_version_id = @cid)
                               OR v.job_id IN (SELECT igj.id FROM dbo.interactive_generation_jobs igj JOIN dbo.lesson_contents lc ON lc.id = igj.lesson_content_id JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id WHERE cu.curriculum_version_id = @cid);

                        IF OBJECT_ID(N'dbo.interactive_activity_attempts', N'U') IS NOT NULL
                            DELETE a FROM dbo.interactive_activity_attempts a
                            JOIN dbo.interactive_activities ia ON ia.id = a.activity_id
                            JOIN dbo.lesson_contents lc ON lc.id = ia.lesson_content_id
                            JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id
                            WHERE cu.curriculum_version_id = @cid;

                        IF OBJECT_ID(N'dbo.interactive_activity_reviews', N'U') IS NOT NULL
                            DELETE r FROM dbo.interactive_activity_reviews r
                            JOIN dbo.interactive_activities ia ON ia.id = r.activity_id
                            JOIN dbo.lesson_contents lc ON lc.id = ia.lesson_content_id
                            JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id
                            WHERE cu.curriculum_version_id = @cid;

                        IF OBJECT_ID(N'dbo.interactive_generation_jobs', N'U') IS NOT NULL
                            DELETE igj FROM dbo.interactive_generation_jobs igj
                            WHERE igj.lesson_content_id IN (SELECT lc.id FROM dbo.lesson_contents lc JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id WHERE cu.curriculum_version_id = @cid)
                               OR igj.snapshot_id IN (SELECT cls.id FROM dbo.canonical_lesson_snapshots cls JOIN dbo.lesson_contents lc ON lc.id = cls.lesson_content_id JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id WHERE cu.curriculum_version_id = @cid);

                        IF OBJECT_ID(N'dbo.interactive_activities', N'U') IS NOT NULL
                            DELETE ia FROM dbo.interactive_activities ia
                            WHERE ia.lesson_content_id IN (SELECT lc.id FROM dbo.lesson_contents lc JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id WHERE cu.curriculum_version_id = @cid)
                               OR ia.snapshot_id IN (SELECT cls.id FROM dbo.canonical_lesson_snapshots cls JOIN dbo.lesson_contents lc ON lc.id = cls.lesson_content_id JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id WHERE cu.curriculum_version_id = @cid);

                        IF OBJECT_ID(N'dbo.canonical_lesson_snapshots', N'U') IS NOT NULL
                            DELETE cls FROM dbo.canonical_lesson_snapshots cls
                            JOIN dbo.lesson_contents lc ON lc.id = cls.lesson_content_id
                            JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id
                            WHERE cu.curriculum_version_id = @cid;

                        DELETE lc FROM dbo.lesson_contents lc
                        JOIN dbo.curriculum_units cu ON cu.id = lc.curriculum_unit_id
                        WHERE cu.curriculum_version_id = @cid;

                        DELETE lm FROM dbo.learning_materials lm
                        JOIN dbo.curriculum_units cu ON cu.id = lm.curriculum_unit_id
                        WHERE cu.curriculum_version_id = @cid;
                    END
                    """, cmd => cmd.Parameters.AddWithValue("@cid", curriculumId));
                }

                await ExecuteCleanupAsync(conn, """
                    DECLARE @tracks TABLE (id uniqueidentifier PRIMARY KEY, rule_set_id uniqueidentifier);
                    DECLARE @components TABLE (id uniqueidentifier PRIMARY KEY);
                    DECLARE @deletableComponents TABLE (id uniqueidentifier PRIMARY KEY);
                    INSERT @tracks(id, rule_set_id)
                    SELECT DISTINCT et.id, et.rule_set_id
                    FROM dbo.exam_tracks et
                    WHERE et.id = @tid
                       OR et.rule_set_id = @rsid
                       OR et.code LIKE '%' + @suffix + '%'
                       OR et.rule_set_id IN (SELECT id FROM dbo.admission_rule_sets WHERE code LIKE '%' + @suffix + '%')
                       OR et.id IN (SELECT exam_track_id FROM dbo.school_exam_offerings WHERE school_id = @sid OR school_id IN (SELECT id FROM dbo.schools WHERE code LIKE '%' + @suffix + '%'))
                       OR et.id IN (SELECT TrackId FROM dbo.academic_flows WHERE SchoolId = @sid OR SchoolId IN (SELECT id FROM dbo.schools WHERE code LIKE '%' + @suffix + '%'));

                    INSERT @components(id)
                    SELECT DISTINCT tc.exam_component_id
                    FROM dbo.exam_track_components tc
                    WHERE tc.exam_track_id IN (SELECT id FROM @tracks);

                    DELETE FROM dbo.exam_track_components
                    WHERE exam_track_id IN (SELECT id FROM @tracks);

                    INSERT @deletableComponents(id)
                    SELECT c.id
                    FROM @components c
                    WHERE NOT EXISTS
                    (
                        SELECT 1
                        FROM dbo.exam_track_components tc
                        WHERE tc.exam_component_id = c.id
                    );

                    DELETE FROM dbo.academic_flows WHERE SchoolId = @sid OR TrackId IN (SELECT id FROM @tracks);
                    DELETE ecs
                    FROM dbo.exam_component_skills ecs
                    WHERE ecs.exam_component_id IN (SELECT id FROM @deletableComponents);
                    DELETE ecc
                    FROM dbo.exam_component_curricula ecc
                    WHERE ecc.exam_component_id IN (SELECT id FROM @deletableComponents);
                    DELETE pep
                    FROM dbo.past_exam_papers pep
                    WHERE pep.component_id IN (SELECT id FROM @deletableComponents);
                    DELETE FROM dbo.exam_components
                    WHERE id IN (SELECT id FROM @deletableComponents);
                    DELETE FROM dbo.school_exam_offerings WHERE school_id = @sid OR exam_track_id IN (SELECT id FROM @tracks);
                    DELETE FROM dbo.exam_tracks WHERE id IN (SELECT id FROM @tracks);
                    DELETE FROM dbo.admission_rule_sets WHERE id = @rsid OR id IN (SELECT rule_set_id FROM @tracks);
                    DELETE FROM dbo.schools WHERE code LIKE '%' + @suffix + '%';
                    """, cmd =>
                {
                    cmd.Parameters.AddWithValue("@tid", _trackId);
                    cmd.Parameters.AddWithValue("@rsid", _ruleSetId);
                    cmd.Parameters.AddWithValue("@sid", _schoolId);
                    cmd.Parameters.AddWithValue("@suffix", Suffix);
                });

                foreach (var cid in curriculumIds)
                {
                    await ExecuteCleanupAsync(conn, """
                        DELETE FROM dbo.curriculum_units WHERE curriculum_version_id = @cid AND parent_unit_id IS NOT NULL;
                        DELETE FROM dbo.curriculum_units WHERE curriculum_version_id = @cid;
                        DELETE FROM dbo.curriculum_versions WHERE id = @cid;
                        """, cmd => cmd.Parameters.AddWithValue("@cid", cid));
                }

                await ExecuteCleanupAsync(conn, "DELETE FROM dbo.schools WHERE id = @sid", cmd => cmd.Parameters.AddWithValue("@sid", _schoolId));

                foreach (var subjectName in _subjectNames)
                {
                    await ExecuteCleanupAsync(conn, """
                        DELETE sp FROM dbo.skill_prerequisites sp
                        JOIN dbo.skills s ON s.id = sp.skill_id OR s.id = sp.prerequisite_skill_id
                        JOIN dbo.knowledge_topics kt ON kt.id = s.topic_id
                        JOIN dbo.knowledge_domains kd ON kd.id = kt.domain_id
                        JOIN dbo.subjects sub ON sub.id = kd.subject_id
                        WHERE sub.name = @name;

                        DELETE s FROM dbo.skills s
                        JOIN dbo.knowledge_topics kt ON kt.id = s.topic_id
                        JOIN dbo.knowledge_domains kd ON kd.id = kt.domain_id
                        JOIN dbo.subjects sub ON sub.id = kd.subject_id
                        WHERE sub.name = @name;

                        DELETE kt FROM dbo.knowledge_topics kt
                        JOIN dbo.knowledge_domains kd ON kd.id = kt.domain_id
                        JOIN dbo.subjects sub ON sub.id = kd.subject_id
                        WHERE sub.name = @name;

                        DELETE kd FROM dbo.knowledge_domains kd
                        JOIN dbo.subjects sub ON sub.id = kd.subject_id
                        WHERE sub.name = @name;

                        DELETE FROM dbo.subjects WHERE name = @name;
                        """, cmd => cmd.Parameters.AddWithValue("@name", subjectName));
                }

                if (UserId != Guid.Empty)
                {
                    await ExecuteCleanupAsync(conn, """
                        DELETE FROM dbo.user_roles WHERE user_id = @uid;
                        IF NOT EXISTS (SELECT 1 FROM dbo.audit_logs WHERE actor_id = @uid)
                            DELETE FROM dbo.users WHERE id = @uid;
                        """, cmd => cmd.Parameters.AddWithValue("@uid", UserId));
                }
            }
            finally
            {
                try { Directory.Delete(_stagingRoot, true); } catch { }
            }
        }

        private static async Task ExecuteCleanupAsync(SqlConnection conn, string sql, Action<SqlCommand> bind)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            bind(cmd);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private static string GetRequiredReviewQaConnectionString()
    {
        Assert.Equal("1", Environment.GetEnvironmentVariable("TPAI_RUN_REVIEW_QA_INTEGRATION"));
        var configured = Environment.GetEnvironmentVariable("TPAI_REVIEW_QA_CONNECTION_STRING");
        Assert.False(string.IsNullOrWhiteSpace(configured));
        var builder = new SqlConnectionStringBuilder(configured);
        Assert.Equal("TalentPrepAI_Review_3NF", builder.InitialCatalog);
        Assert.NotEqual(ApplicationIntent.ReadOnly, builder.ApplicationIntent);
        return configured;
    }

    private sealed class ReviewQaFactAttribute : FactAttribute
    {
        public ReviewQaFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("TPAI_RUN_REVIEW_QA_INTEGRATION") != "1")
            {
                Skip = "Review QA integration is opt-in through TPAI_RUN_REVIEW_QA_INTEGRATION=1.";
                return;
            }
            var configured = Environment.GetEnvironmentVariable("TPAI_REVIEW_QA_CONNECTION_STRING");
            if (string.IsNullOrWhiteSpace(configured))
            {
                Skip = "Set TPAI_REVIEW_QA_CONNECTION_STRING to TalentPrepAI_Review_3NF.";
                return;
            }
            var builder = new SqlConnectionStringBuilder(configured);
            if (!string.Equals(builder.InitialCatalog, "TalentPrepAI_Review_3NF", StringComparison.OrdinalIgnoreCase) ||
                builder.ApplicationIntent == ApplicationIntent.ReadOnly)
                Skip = "Review QA integration only runs against the named main database with a writable connection.";
        }
    }

    private sealed class SqlServerCrudFactAttribute : FactAttribute
    {
        public SqlServerCrudFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("TPAI_RUN_SQLSERVER_CRUD") != "1")
            {
                Skip = "Destructive SQL CRUD is opt-in through scripts/test-local.ps1 -RunSqlServerCrudSmoke.";
                return;
            }

            var configured = Environment.GetEnvironmentVariable("TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING");
            if (string.IsNullOrWhiteSpace(configured))
            {
                Skip = "Set a disposable LocalDB CRUD connection string.";
                return;
            }

            var builder = new SqlConnectionStringBuilder(configured);
            if (!builder.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase)
                || !builder.InitialCatalog.EndsWith("_Test", StringComparison.OrdinalIgnoreCase)
                || builder.ApplicationIntent == ApplicationIntent.ReadOnly)
                Skip = "Destructive SQL CRUD only runs against LocalDB catalogs ending _Test.";
        }
    }
}
