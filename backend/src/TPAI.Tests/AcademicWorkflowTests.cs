using TPAI.Module.ExamReadiness.Academic;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.Learning.Domain;
using TPAI.Module.Learning.Infrastructure;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpoints;
using Xunit;

namespace TPAI.Tests;

public class AcademicWorkflowTests
{
    [Fact]
    public async Task Shared_setup_reloads_five_targets_and_blocks_unapproved_content_and_retries()
    {
        var id = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<ExamReadinessDbContext>().UseInMemoryDatabase(id.ToString())
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning)).Options;
        using var db = new ExamReadinessDbContext(options);
        using var learning = new LearningDbContext(new DbContextOptionsBuilder<LearningDbContext>()
            .UseInMemoryDatabase($"subjects-{id}").Options);
        var schools = new[] { "THPT chuyên Lê Hồng Phong", "THPT Nguyễn Thị Minh Khai" }
            .Select(name => new School { Id = Guid.NewGuid(), Name = name, Code = name, ProvinceCode = "79", IsActive = true }).ToArray();
        db.Schools.AddRange(schools);
        var papers = new[] { "Toán", "Ngữ văn", "Tiếng Anh", "Vật lý", "Hóa học" }.Select((name, i) =>
        {
            var subject = new Subject { Id = Guid.NewGuid(), Name = name, Code = $"M{i}", IsActive = true };
            learning.Subjects.Add(subject);
            var key = Guid.NewGuid();
            return new SetupPaper(key, new ComponentRequest($"BT-{key:N}", name, subject.Id, 10, 90, null, null,
                true, "PROVINCE", "Đơn vị thử nghiệm", i < 3 ? "COMMON" : "SPECIALIZED", "2027"), null);
        }).ToArray();
        await db.SaveChangesAsync();
        await learning.SaveChangesAsync();
        var directions = schools.Select((s, i) => new Direction(s.Id, $"Chuyên {papers[i + 3].Paper.Name}",
            papers.Take(3).Select(p => new Scoring(p.Id, 1, true)).Append(new Scoring(papers[3 + i].Id, 2, true)).ToArray(), null)).ToArray();
        var setup = new AdmissionSetup(id, null, new RuleSetRequest($"TS-{id:N}", "TP.HCM", 1, 2027,
            "PROVINCE", "79", null, null, null, null, null, false), papers, directions);
        Assert.Null(await SaveAdmissions(setup, db, learning, actor, default));
        using var read = new ExamReadinessDbContext(options);
        Assert.NotNull(await SaveAdmissions(setup, read, learning, actor, default));
        var rule = await read.AdmissionRuleSets.SingleAsync();
        Assert.Equal("DRAFT", rule.Status);
        Assert.Null(rule.SourceReference);
        Assert.Equal(2, await read.ExamTracks.CountAsync());
        Assert.Equal(5, await read.ExamComponents.CountAsync());
        Assert.Equal(8, await read.ExamTrackComponents.CountAsync());
        Assert.Equal(2, await read.SchoolExamOfferings.CountAsync());
        Assert.Equal(5, await read.ExamComponentCurricula.Select(x => x.CurriculumVersionId).Distinct().CountAsync());
        Assert.Equal(6, await read.ExamTrackComponents.CountAsync(x => x.Weight == 1));
        Assert.Equal(2, await read.ExamTrackComponents.CountAsync(x => x.Weight == 2));
        var before = await InspectRule(read, rule, default);
        Assert.Equal(2, before.Programs.Count);
        Assert.All(before.Programs, p => Assert.Equal(4, p.Papers.Count));
        Assert.NotEmpty(before.Blockers);
        var blocked = await PublishAdmissions(read, rule, actor, default);
        Assert.Equal(409, ((IStatusCodeHttpResult)blocked!).StatusCode);
        Assert.Equal("DRAFT", rule.Status);
        rule.SourceReference = "Nguồn thử nghiệm";
        rule.BlueprintSourceDecision = "VERIFIED";
        rule.BlueprintSourceEvidence = "Văn bản kiểm thử";
        rule.BlueprintSourceType = "OFFICIAL_DOCUMENT";
        rule.BlueprintSourceReviewNote = "Đã kiểm tra";
        rule.BlueprintSourceReviewedBy = actor;
        rule.BlueprintSourceReviewedAt = DateTime.UtcNow;
        foreach (var version in await read.CurriculumVersions.ToListAsync())
        {
            version.Status = "PUBLISHED";
            var unit = new CurriculumUnit { Id = Guid.NewGuid(), CurriculumVersionId = version.Id, UnitType = "LESSON", IsActive = true, Title = "Bài" };
            read.CurriculumUnits.Add(unit);
            read.LessonContents.Add(new LessonContent { Id = Guid.NewGuid(), CurriculumUnitId = unit.Id, Title = "Bài",
                ContentType = "TEXT", ContentJson = """{"body":"Kiểm thử","citations":[{"status":"VERIFIED"}]}""", ApprovalStatus = "APPROVED" });
        }
        await read.SaveChangesAsync();
        var ready = await InspectRule(read, rule, default);
        Assert.Empty(ready.Blockers);
        Assert.False(StudentVisible(rule.Status, ready.Programs.Count, ready.Blockers.Count));
        await using var host = await InteractiveGradingAndEndpointsTests.InteractiveTestHost.StartAsync(options);
        using var student = host.StudentClient();
        using var manager = host.ManagerClient();
        const string path = "/api/student/programs";
        async Task<int> Access(ProgramView p, Guid? version) =>
            (int)(await student.GetAsync($"{path}?offeringId={p.Id}&curriculumId={version}")).StatusCode;
        async Task<HttpStatusCode> Choose(ProgramView p) =>
            (await student.PostAsync($"{path}/{p.Id}/select", null)).StatusCode;
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await Choose(ready.Programs[0]));
        Assert.Empty(await PublishedPrograms(read, null, default));
        Assert.Equal(404, await Access(ready.Programs[0], ready.Programs[0].Papers[0].CurriculumId));
        Assert.Null(await PublishAdmissions(read, rule, actor, default));
        Assert.Equal(actor, rule.PublishedBy);
        Assert.NotNull(await PublishAdmissions(read, rule, actor, default));
        var catalog = await student.GetFromJsonAsync<JsonElement[]>(path);
        Assert.Equal(2, catalog!.Length);
        Assert.All(catalog, p => Assert.Equal(4, p.GetProperty("papers").GetArrayLength()));
        Assert.Equal(404, await Access(ready.Programs[0], ready.Programs[0].Papers[0].CurriculumId));
        Assert.Equal(HttpStatusCode.OK, await Choose(ready.Programs[0]));
        Assert.Equal(HttpStatusCode.OK, await Choose(ready.Programs[0]));
        Assert.Single(await read.LearnerAdmissionTargets.AsNoTracking().ToListAsync());
        Assert.Equal(200, await Access(ready.Programs[0], ready.Programs[0].Papers[0].CurriculumId));
        Assert.Equal(404, await Access(ready.Programs[0], ready.Programs[1].Papers[3].CurriculumId));
        Assert.Equal(HttpStatusCode.OK, await Choose(ready.Programs[1]));
        Assert.Equal(ready.Programs[1].TrackId, (await read.LearnerAdmissionTargets.SingleAsync(x => x.IsCurrent)).ExamTrackId);
        Assert.NotNull((await read.LearnerAdmissionTargets.SingleAsync(x => !x.IsCurrent)).EndedAt);
        var lesson = await read.LessonContents.FirstAsync();
        var original = lesson.ContentJson;
        lesson.ContentJson = """{"body":"Kiểm thử","citations":[{"status":"ACCEPTED_UNRESOLVED"}]}""";
        await read.SaveChangesAsync();
        Assert.Empty(await PublishedPrograms(read, null, default));
        lesson.ContentJson = original;
        (await read.LessonContents.FirstAsync()).ApprovalStatus = "DRAFT";
        await read.SaveChangesAsync();
        Assert.NotEmpty((await InspectRule(read, rule, default)).Blockers);
        Assert.Equal(404, await Access(ready.Programs[1], ready.Programs[1].Papers[0].CurriculumId));
    }

    [Theory]
    [InlineData("DRAFT", 2, 0, false)]
    [InlineData("PUBLISHED", 0, 0, false)]
    [InlineData("PUBLISHED", 2, 1, false)]
    [InlineData("PUBLISHED", 2, 0, true)]
    public void Student_release_requires_explicit_publication_and_complete_program(string status, int offerings, int blockers, bool expected)
        => Assert.Equal(expected, AcademicEndpoints.StudentVisible(status, offerings, blockers));

    [Fact]
    public void Student_lesson_excludes_internal_review_metadata()
        => Assert.Equal("Nội dung", AcademicEndpoints.StudentBody("""{"body":"Nội dung","reviewedBy":"private"}"""));
}
