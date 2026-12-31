using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.ExamReadiness.Interactive;
using TPAI.Module.Learning.Domain;
using TPAI.Module.Learning.Infrastructure;
using TPAI.Module.PlatformWorkspaces.Domain;
using TPAI.Module.PlatformWorkspaces.Infrastructure;
using Xunit;

namespace TPAI.Tests;

public sealed class AdmissionArchitectureV3Tests
{
    [Fact]
    public void Exam_component_is_intrinsic_and_track_specific_values_live_on_the_association()
    {
        using var db = new ExamReadinessDbContext(
            new DbContextOptionsBuilder<ExamReadinessDbContext>()
                .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=ModelOnly_Test;Trusted_Connection=True")
                .Options);

        var component = db.Model.FindEntityType(typeof(ExamComponent))!;
        var association = db.Model.FindEntityType(typeof(ExamTrackComponent))!;

        Assert.Equal("exam_components", component.GetTableName());
        Assert.NotNull(component.FindProperty(nameof(ExamComponent.AuthorityScope)));
        Assert.NotNull(component.FindProperty(nameof(ExamComponent.ExamType)));
        Assert.NotNull(component.FindProperty(nameof(ExamComponent.ExamVersion)));
        Assert.Null(component.FindProperty(nameof(ExamComponent.ExamTrackId)));
        Assert.Null(component.FindProperty(nameof(ExamComponent.Weight)));
        Assert.Null(component.FindProperty(nameof(ExamComponent.DisplayOrder)));

        Assert.Equal("exam_track_components", association.GetTableName());
        Assert.NotNull(association.FindProperty(nameof(ExamTrackComponent.ExamTrackId)));
        Assert.NotNull(association.FindProperty(nameof(ExamTrackComponent.ExamComponentId)));
        Assert.NotNull(association.FindProperty(nameof(ExamTrackComponent.Weight)));
        Assert.NotNull(association.FindProperty(nameof(ExamTrackComponent.DisplayOrder)));
        Assert.NotNull(association.FindProperty(nameof(ExamTrackComponent.IsRequired)));
    }

    [Fact]
    public void Same_subject_components_are_distinct_and_track_coefficients_are_independent()
    {
        var subjectId = Guid.NewGuid();
        var common = new ExamComponent
        {
            Id = Guid.NewGuid(),
            SubjectId = subjectId,
            Code = "MATH-COMMON",
            Name = "Toán chung",
            AuthorityScope = "PROVINCE",
            AuthorityName = "SỞ GDĐT",
            ExamType = "COMMON",
            ExamVersion = "2026",
            MaxScore = 10
        };
        var specialized = new ExamComponent
        {
            Id = Guid.NewGuid(),
            SubjectId = subjectId,
            Code = "MATH-SPECIALIZED",
            Name = "Toán chuyên",
            AuthorityScope = "PROVINCE",
            AuthorityName = "SỞ GDĐT",
            ExamType = "SPECIALIZED",
            ExamVersion = "2026",
            MaxScore = 10
        };
        var regular = new ExamTrackComponent
        {
            ExamTrackId = Guid.NewGuid(),
            ExamComponentId = common.Id,
            Weight = 1,
            DisplayOrder = 1,
            IsRequired = true,
            IsActive = true
        };
        var specializedTrack = new ExamTrackComponent
        {
            ExamTrackId = Guid.NewGuid(),
            ExamComponentId = common.Id,
            Weight = 2,
            DisplayOrder = 1,
            IsRequired = true,
            IsActive = true
        };

        Assert.Equal(subjectId, specialized.SubjectId);
        Assert.NotEqual(common.Id, specialized.Id);
        Assert.NotEqual(common.Code, specialized.Code);
        Assert.Equal(1, regular.Weight);
        Assert.Equal(2, specializedTrack.Weight);
    }

    [Fact]
    public void Historical_paper_and_curriculum_are_component_scoped()
    {
        using var db = new ExamReadinessDbContext(
            new DbContextOptionsBuilder<ExamReadinessDbContext>()
                .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=ModelOnly_Test;Trusted_Connection=True")
                .Options);

        var curriculumLink = db.Model.FindEntityType(typeof(ExamComponentCurriculum))!;
        var paper = db.Model.FindEntityType(typeof(PastExamPaper))!;

        Assert.Equal("exam_component_curricula", curriculumLink.GetTableName());
        Assert.NotNull(curriculumLink.FindProperty(nameof(ExamComponentCurriculum.ExamComponentId)));
        Assert.NotNull(curriculumLink.FindProperty(nameof(ExamComponentCurriculum.CurriculumVersionId)));
        Assert.NotNull(curriculumLink.FindProperty(nameof(ExamComponentCurriculum.IsPrimary)));

        Assert.Equal("past_exam_papers", paper.GetTableName());
        Assert.NotNull(paper.FindProperty(nameof(PastExamPaper.ComponentId)));
        Assert.NotNull(paper.FindProperty(nameof(PastExamPaper.ExamYear)));
        Assert.Null(paper.FindProperty(nameof(PastExamPaper.OfferingId)));
    }

    [Fact]
    public void Published_curriculum_resolution_returns_null_without_exactly_one_eligible_candidate()
    {
        var eligible = Guid.NewGuid();

        Assert.Null(BlueprintApply.SelectSingleEligiblePublishedCurriculum([]));
        Assert.Null(BlueprintApply.SelectSingleEligiblePublishedCurriculum([Guid.NewGuid(), Guid.NewGuid()]));
        Assert.Equal(eligible, BlueprintApply.SelectSingleEligiblePublishedCurriculum([eligible]));
    }

    private static string GetRequiredLocalDbCrudConnectionString()
    {
        Assert.Equal("1", Environment.GetEnvironmentVariable("TPAI_RUN_SQLSERVER_CRUD"));
        var cs = Environment.GetEnvironmentVariable("TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING");
        Assert.False(string.IsNullOrWhiteSpace(cs));
        var builder = new SqlConnectionStringBuilder(cs);
        Assert.StartsWith("(localdb)", builder.DataSource, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("_Test", builder.InitialCatalog, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(ApplicationIntent.ReadOnly, builder.ApplicationIntent);
        return cs!;
    }

    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task SqlServer_RepresentativeDataset_SharedComponentsPapersAndStudentAuthorization()
    {
        var cs = GetRequiredLocalDbCrudConnectionString();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var examOptions = new DbContextOptionsBuilder<ExamReadinessDbContext>().UseSqlServer(cs).Options;
        var learningOptions = new DbContextOptionsBuilder<LearningDbContext>().UseSqlServer(cs).Options;
        var platformOptions = new DbContextOptionsBuilder<PlatformWorkspacesDbContext>().UseSqlServer(cs).Options;

        var subjectIds = new List<Guid>();
        var schoolIds = new List<Guid>();
        var ruleSetIds = new List<Guid>();
        var trackIds = new List<Guid>();
        var componentIds = new List<Guid>();
        var curriculumIds = new List<Guid>();
        var materialIds = new List<Guid>();
        var unitIds = new List<Guid>();
        var userIds = new List<Guid>();
        try
        {
            Guid managerId;
            Guid studentId;
            await using (var platform = new PlatformWorkspacesDbContext(platformOptions))
            {
                var manager = new User { Id = Guid.NewGuid(), Email = $"v3mgr-{suffix}@example.local", PasswordHash = "pbkdf2$1$c2FsdA==$aGFzaA==", FullName = "V3 Manager", AccountStatus = "ACTIVE", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
                var student = new User { Id = Guid.NewGuid(), Email = $"v3stu-{suffix}@example.local", PasswordHash = "pbkdf2$1$c2FsdA==$aGFzaA==", FullName = "V3 Student", AccountStatus = "ACTIVE", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
                platform.Users.AddRange(manager, student);
                await platform.SaveChangesAsync();
                managerId = manager.Id;
                studentId = student.Id;
                userIds.AddRange([managerId, studentId]);
            }

            Guid mathSubjectId, literatureSubjectId, englishSubjectId, physicsSubjectId;
            await using (var learning = new LearningDbContext(learningOptions))
            {
                var subjects = new[]
                {
                    new Subject { Id = Guid.NewGuid(), Code = $"V3M{suffix}", Name = $"Toán V3 {suffix}", IsActive = true },
                    new Subject { Id = Guid.NewGuid(), Code = $"V3L{suffix}", Name = $"Ngữ văn V3 {suffix}", IsActive = true },
                    new Subject { Id = Guid.NewGuid(), Code = $"V3E{suffix}", Name = $"Tiếng Anh V3 {suffix}", IsActive = true },
                    new Subject { Id = Guid.NewGuid(), Code = $"V3P{suffix}", Name = $"Vật lí V3 {suffix}", IsActive = true }
                };
                learning.Subjects.AddRange(subjects);
                await learning.SaveChangesAsync();
                subjectIds.AddRange(subjects.Select(s => s.Id));
                mathSubjectId = subjects[0].Id;
                literatureSubjectId = subjects[1].Id;
                englishSubjectId = subjects[2].Id;
                physicsSubjectId = subjects[3].Id;
            }

            Guid schoolAId, schoolBId, mathTrackId, physicsTrackId;
            Guid commonMathId, commonLiteratureId, commonEnglishId, specializedMathId, specializedPhysicsId;
            Guid commonMathCurriculumId, commonLiteratureCurriculumId, commonEnglishCurriculumId, specializedMathCurriculumId, specializedPhysicsCurriculumId;
            await using (var exam = new ExamReadinessDbContext(examOptions))
            {
                var now = DateTime.UtcNow;
                var schools = new[]
                {
                    new School { Id = Guid.NewGuid(), Code = $"V3A{suffix}", Name = $"Lê Hồng Phong V3 {suffix}", ProvinceCode = "79", IsActive = true, CreatedAt = now, UpdatedAt = now },
                    new School { Id = Guid.NewGuid(), Code = $"V3B{suffix}", Name = $"Trần Đại Nghĩa V3 {suffix}", ProvinceCode = "79", IsActive = true, CreatedAt = now, UpdatedAt = now }
                };
                exam.Schools.AddRange(schools);
                await exam.SaveChangesAsync();
                schoolIds.AddRange(schools.Select(s => s.Id));
                schoolAId = schools[0].Id;
                schoolBId = schools[1].Id;

                var ruleSets = new[]
                {
                    new AdmissionRuleSet { Id = Guid.NewGuid(), Code = $"RSM{suffix}", Name = $"Chuyên Toán V3 {suffix}", VersionNo = 1, AcademicYear = 2027, ScopeType = "NATIONAL", Status = "DRAFT", IsPilot = false, CreatedAt = now },
                    new AdmissionRuleSet { Id = Guid.NewGuid(), Code = $"RSP{suffix}", Name = $"Chuyên Vật lí V3 {suffix}", VersionNo = 1, AcademicYear = 2027, ScopeType = "NATIONAL", Status = "DRAFT", IsPilot = false, CreatedAt = now }
                };
                exam.AdmissionRuleSets.AddRange(ruleSets);
                await exam.SaveChangesAsync();
                ruleSetIds.AddRange(ruleSets.Select(r => r.Id));

                var tracks = new[]
                {
                    new ExamTrack { Id = Guid.NewGuid(), RuleSetId = ruleSets[0].Id, Code = $"MT{suffix}", Name = $"Chuyên Toán {suffix}", IsActive = true, CreatedAt = now },
                    new ExamTrack { Id = Guid.NewGuid(), RuleSetId = ruleSets[1].Id, Code = $"PT{suffix}", Name = $"Chuyên Vật lí {suffix}", IsActive = true, CreatedAt = now }
                };
                exam.ExamTracks.AddRange(tracks);
                await exam.SaveChangesAsync();
                trackIds.AddRange(tracks.Select(t => t.Id));
                mathTrackId = tracks[0].Id;
                physicsTrackId = tracks[1].Id;

                ExamComponent Component(string code, string name, Guid subjectId, string examType) => new()
                {
                    Id = Guid.NewGuid(), Code = code, Name = name, SubjectId = subjectId,
                    AuthorityScope = "PROVINCE", AuthorityName = "SỞ GDĐT TEST", ExamType = examType, ExamVersion = "2027",
                    MaxScore = 10m, IsActive = true
                };
                var components = new[]
                {
                    Component($"MATH-COMMON-{suffix}", "Toán chung", mathSubjectId, "COMMON"),
                    Component($"LIT-COMMON-{suffix}", "Ngữ văn chung", literatureSubjectId, "COMMON"),
                    Component($"ENG-COMMON-{suffix}", "Tiếng Anh chung", englishSubjectId, "COMMON"),
                    Component($"MATH-SPEC-{suffix}", "Toán chuyên", mathSubjectId, "SPECIALIZED"),
                    Component($"PHYS-SPEC-{suffix}", "Vật lí chuyên", physicsSubjectId, "SPECIALIZED")
                };
                exam.ExamComponents.AddRange(components);
                await exam.SaveChangesAsync();
                componentIds.AddRange(components.Select(c => c.Id));
                commonMathId = components[0].Id;
                commonLiteratureId = components[1].Id;
                commonEnglishId = components[2].Id;
                specializedMathId = components[3].Id;
                specializedPhysicsId = components[4].Id;

                var curricula = components.Select((component, index) => new CurriculumVersion
                {
                    Id = Guid.NewGuid(), Code = $"CT{suffix}{index + 1}", Name = $"Chương trình {component.Name} V3 {suffix}",
                    VersionNo = 1, Status = "PUBLISHED", CreatedBy = managerId, PublishedBy = managerId, PublishedAt = now, CreatedAt = now
                }).ToArray();
                exam.CurriculumVersions.AddRange(curricula);
                await exam.SaveChangesAsync();
                curriculumIds.AddRange(curricula.Select(c => c.Id));
                commonMathCurriculumId = curricula[0].Id;
                commonLiteratureCurriculumId = curricula[1].Id;
                commonEnglishCurriculumId = curricula[2].Id;
                specializedMathCurriculumId = curricula[3].Id;
                specializedPhysicsCurriculumId = curricula[4].Id;

                var trackComponents = new[]
                {
                    new ExamTrackComponent { Id = Guid.NewGuid(), ExamTrackId = mathTrackId, ExamComponentId = commonMathId, Weight = 1m, IsRequired = true, DisplayOrder = 1, IsActive = true, CreatedAt = now },
                    new ExamTrackComponent { Id = Guid.NewGuid(), ExamTrackId = mathTrackId, ExamComponentId = commonLiteratureId, Weight = 1m, IsRequired = true, DisplayOrder = 2, IsActive = true, CreatedAt = now },
                    new ExamTrackComponent { Id = Guid.NewGuid(), ExamTrackId = mathTrackId, ExamComponentId = commonEnglishId, Weight = 1m, IsRequired = true, DisplayOrder = 3, IsActive = true, CreatedAt = now },
                    new ExamTrackComponent { Id = Guid.NewGuid(), ExamTrackId = mathTrackId, ExamComponentId = specializedMathId, Weight = 2m, IsRequired = true, DisplayOrder = 4, IsActive = true, CreatedAt = now },
                    new ExamTrackComponent { Id = Guid.NewGuid(), ExamTrackId = physicsTrackId, ExamComponentId = commonMathId, Weight = 1.5m, IsRequired = true, DisplayOrder = 1, IsActive = true, CreatedAt = now },
                    new ExamTrackComponent { Id = Guid.NewGuid(), ExamTrackId = physicsTrackId, ExamComponentId = commonLiteratureId, Weight = 1m, IsRequired = true, DisplayOrder = 2, IsActive = true, CreatedAt = now },
                    new ExamTrackComponent { Id = Guid.NewGuid(), ExamTrackId = physicsTrackId, ExamComponentId = commonEnglishId, Weight = 1m, IsRequired = true, DisplayOrder = 3, IsActive = true, CreatedAt = now },
                    new ExamTrackComponent { Id = Guid.NewGuid(), ExamTrackId = physicsTrackId, ExamComponentId = specializedPhysicsId, Weight = 2m, IsRequired = true, DisplayOrder = 4, IsActive = true, CreatedAt = now }
                };
                exam.ExamTrackComponents.AddRange(trackComponents);
                exam.ExamComponentCurricula.AddRange(components.Select((component, index) => new ExamComponentCurriculum
                {
                    Id = Guid.NewGuid(), ExamComponentId = component.Id, CurriculumVersionId = curricula[index].Id,
                    IsPrimary = true, IsActive = true, CreatedAt = now
                }));
                exam.SchoolExamOfferings.AddRange(new[]
                {
                    new SchoolExamOffering { Id = Guid.NewGuid(), SchoolId = schoolAId, ExamTrackId = mathTrackId, IsActive = true, CreatedAt = now },
                    new SchoolExamOffering { Id = Guid.NewGuid(), SchoolId = schoolBId, ExamTrackId = physicsTrackId, IsActive = true, CreatedAt = now },
                    new SchoolExamOffering { Id = Guid.NewGuid(), SchoolId = schoolAId, ExamTrackId = physicsTrackId, IsActive = true, CreatedAt = now }
                });
                await exam.SaveChangesAsync();

                var unit = new CurriculumUnit { Id = Guid.NewGuid(), CurriculumVersionId = commonMathCurriculumId, UnitType = "LESSON", Title = "Bài Toán chung V3", SortOrder = 1, EstimatedMinutes = 45, IsActive = true };
                var material = new LearningMaterial
                {
                    Id = Guid.NewGuid(), CurriculumUnitId = unit.Id, UploadedBy = managerId, Title = $"Đề Toán chung {suffix}.pdf",
                    MaterialType = "PDF", StorageUri = $"local-staging://v3-{suffix}/common-math.pdf", SourceCitation = "Nguồn kiểm thử V3",
                    ApprovalStatus = "DRAFT", CreatedAt = now
                };
                exam.CurriculumUnits.Add(unit);
                exam.LearningMaterials.Add(material);
                await exam.SaveChangesAsync();
                unitIds.Add(unit.Id);
                materialIds.Add(material.Id);

                exam.PastExamPapers.Add(new PastExamPaper
                {
                    Id = Guid.NewGuid(), ComponentId = commonMathId, ExamYear = 2025, SessionCode = $"S{suffix}", PaperCode = $"P{suffix}",
                    AuthorityName = "SỞ GDĐT TEST", ExamVersion = "2027", SourceMaterialId = material.Id,
                    SourceCitation = "Nguồn kiểm thử V3", ApprovalStatus = "APPROVED", CreatedAt = now
                });
                exam.LearnerAdmissionTargets.Add(new LearnerAdmissionTarget
                {
                    Id = Guid.NewGuid(), StudentId = studentId, ExamTrackId = physicsTrackId, IsCurrent = true, ChosenAt = now
                });
                await exam.SaveChangesAsync();
            }

            await using (var exam = new ExamReadinessDbContext(examOptions))
            {
                Assert.Equal(5, await exam.ExamComponents.CountAsync(c => componentIds.Contains(c.Id)));
                var mathWeights = await exam.ExamTrackComponents.AsNoTracking().Where(x => x.ExamTrackId == mathTrackId).ToDictionaryAsync(x => x.ExamComponentId, x => x.Weight);
                var physicsWeights = await exam.ExamTrackComponents.AsNoTracking().Where(x => x.ExamTrackId == physicsTrackId).ToDictionaryAsync(x => x.ExamComponentId, x => x.Weight);
                Assert.Equal(4, mathWeights.Count);
                Assert.Equal(4, physicsWeights.Count);
                Assert.Equal(1m, mathWeights[commonMathId]);
                Assert.Equal(1.5m, physicsWeights[commonMathId]);

                var papers = await exam.PastExamPapers.AsNoTracking().Where(p => p.ComponentId == commonMathId).ToListAsync();
                var paper = Assert.Single(papers);
                Assert.Equal(materialIds[0], paper.SourceMaterialId);
                Assert.True(await exam.ExamTrackComponents.AnyAsync(x => x.ExamTrackId == mathTrackId && x.ExamComponentId == commonMathId && x.IsActive));
                Assert.True(await exam.ExamTrackComponents.AnyAsync(x => x.ExamTrackId == physicsTrackId && x.ExamComponentId == commonMathId && x.IsActive));

                var gate = new SqlSourcePublicationGate(exam);
                Assert.True(await gate.IsStudentAuthorizedForTrackAsync(studentId, physicsTrackId, specializedPhysicsCurriculumId, default));
                Assert.True(await gate.IsStudentAuthorizedForTrackAsync(studentId, mathTrackId, commonMathCurriculumId, default));
                Assert.True(await gate.IsStudentAuthorizedForTrackAsync(studentId, mathTrackId, commonLiteratureCurriculumId, default));
                Assert.False(await gate.IsStudentAuthorizedForTrackAsync(studentId, mathTrackId, specializedMathCurriculumId, default));

                var englishLink = await exam.ExamTrackComponents.SingleAsync(x => x.ExamTrackId == physicsTrackId && x.ExamComponentId == commonEnglishId);
                englishLink.IsActive = false;
                await exam.SaveChangesAsync();
                Assert.False(await gate.IsStudentAuthorizedForTrackAsync(studentId, mathTrackId, commonEnglishCurriculumId, default));
                englishLink.IsActive = true;
                await exam.SaveChangesAsync();
                Assert.True(await gate.IsStudentAuthorizedForTrackAsync(studentId, mathTrackId, commonEnglishCurriculumId, default));

                exam.ExamTrackComponents.Add(new ExamTrackComponent
                {
                    Id = Guid.NewGuid(), ExamTrackId = mathTrackId, ExamComponentId = commonMathId,
                    Weight = 9m, IsRequired = true, DisplayOrder = 99, IsActive = true, CreatedAt = DateTime.UtcNow
                });
                await Assert.ThrowsAsync<DbUpdateException>(() => exam.SaveChangesAsync());
                exam.ChangeTracker.Clear();

                exam.ExamComponentCurricula.Add(new ExamComponentCurriculum
                {
                    Id = Guid.NewGuid(), ExamComponentId = commonMathId, CurriculumVersionId = commonMathCurriculumId,
                    IsPrimary = false, IsActive = true, CreatedAt = DateTime.UtcNow
                });
                await Assert.ThrowsAsync<DbUpdateException>(() => exam.SaveChangesAsync());
                exam.ChangeTracker.Clear();
            }
        }
        finally
        {
            await using var exam = new ExamReadinessDbContext(examOptions);
            if (componentIds.Count > 0) await exam.PastExamPapers.Where(p => componentIds.Contains(p.ComponentId)).ExecuteDeleteAsync();
            if (userIds.Count > 0) await exam.LearnerAdmissionTargets.Where(t => userIds.Contains(t.StudentId)).ExecuteDeleteAsync();
            if (materialIds.Count > 0) await exam.LearningMaterials.Where(m => materialIds.Contains(m.Id)).ExecuteDeleteAsync();
            if (unitIds.Count > 0) await exam.CurriculumUnits.Where(u => unitIds.Contains(u.Id)).ExecuteDeleteAsync();
            if (componentIds.Count > 0) await exam.ExamComponentCurricula.Where(x => componentIds.Contains(x.ExamComponentId)).ExecuteDeleteAsync();
            if (trackIds.Count > 0) await exam.ExamTrackComponents.Where(x => trackIds.Contains(x.ExamTrackId)).ExecuteDeleteAsync();
            if (schoolIds.Count > 0) await exam.SchoolExamOfferings.Where(o => schoolIds.Contains(o.SchoolId)).ExecuteDeleteAsync();
            if (componentIds.Count > 0) await exam.ExamComponents.Where(c => componentIds.Contains(c.Id)).ExecuteDeleteAsync();
            if (trackIds.Count > 0) await exam.ExamTracks.Where(t => trackIds.Contains(t.Id)).ExecuteDeleteAsync();
            if (ruleSetIds.Count > 0) await exam.AdmissionRuleSets.Where(r => ruleSetIds.Contains(r.Id)).ExecuteDeleteAsync();
            if (curriculumIds.Count > 0) await exam.CurriculumVersions.Where(c => curriculumIds.Contains(c.Id)).ExecuteDeleteAsync();
            if (schoolIds.Count > 0) await exam.Schools.Where(s => schoolIds.Contains(s.Id)).ExecuteDeleteAsync();

            await using var learning = new LearningDbContext(learningOptions);
            if (subjectIds.Count > 0) await learning.Subjects.Where(s => subjectIds.Contains(s.Id)).ExecuteDeleteAsync();

            await using var platform = new PlatformWorkspacesDbContext(platformOptions);
            if (userIds.Count > 0) await platform.Users.Where(u => userIds.Contains(u.Id)).ExecuteDeleteAsync();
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
