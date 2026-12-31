using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Domain;

namespace TPAI.Module.ExamReadiness.Infrastructure;

// Read-only projection. BlueprintFlow owns writes to the existing academic_flows table.
internal sealed record AdmissionFlowState(Guid Id, Guid TrackId, Guid? CurriculumId, int Revision,
    DateTime? ApprovedAt, DateTime? PublishedAt);

/// <summary>Read-only schema synchronization context. SQL Server DDL remains authoritative.</summary>
public sealed class ExamReadinessDbContext(DbContextOptions<ExamReadinessDbContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Conventions.Remove(typeof(Microsoft.EntityFrameworkCore.Metadata.Conventions.ForeignKeyIndexConvention));

    private static readonly IReadOnlyDictionary<string, HashSet<string>> IndexNames = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
    {
        ["admission_rule_sets"] = new(StringComparer.Ordinal) { "IX_ruleset_year_status", "UQ_ruleset_code_version" },
        ["exam_tracks"] = new(StringComparer.Ordinal) { "UQ_exam_track_ruleset_code" },
        ["exam_components"] = new(StringComparer.Ordinal) { "IX_components_subject_active", "UQ_component_identity" },
        ["exam_track_components"] = new(StringComparer.Ordinal) { "IX_track_components_component_active", "IX_track_components_track_order", "UQ_track_component" },
        ["exam_component_curricula"] = new(StringComparer.Ordinal) { "IX_component_curricula_version_active", "UX_component_curricula_primary", "UQ_component_curriculum" },
        ["past_exam_papers"] = new(StringComparer.Ordinal) { "IX_past_papers_component_year", "UQ_past_paper_identity" },
        ["learner_admission_targets"] = new(StringComparer.Ordinal) { "UX_student_current_target" },
        ["exam_component_skills"] = new(StringComparer.Ordinal) { "UQ_component_skill" },
        ["curriculum_versions"] = new(StringComparer.Ordinal) { "UQ_curriculum_version" },
        ["curriculum_units"] = new(StringComparer.Ordinal) { "IX_curriculum_units_version_order" },
        ["learning_materials"] = new(StringComparer.Ordinal) { "IX_material_skill_approved" },
        ["lesson_contents"] = new(StringComparer.Ordinal) { "IX_lessons_unit_status" },
        ["questions"] = new(StringComparer.Ordinal) { "IX_questions_skill_status_diff", "UX_question_code_version" },
        ["question_steps"] = new(StringComparer.Ordinal) { "IX_qsteps_question_order", "UQ_question_steps_order" },
        ["assessment_templates"] = new(StringComparer.Ordinal) { "IX_assessment_templates_track_status" },
        ["assessments"] = new(StringComparer.Ordinal) { "IX_assessments_student_status" },
        ["assessment_items"] = new(StringComparer.Ordinal) { "UQ_assessment_item_order", "UQ_assessment_item_question" },
        ["learner_responses"] = new(StringComparer.Ordinal) { "IX_response_practice", "UX_response_assessment_step_attempt" },
        ["readiness_snapshots"] = new(StringComparer.Ordinal) { "IX_readiness_target_time" },
        ["schools"] = new(StringComparer.Ordinal) { "IX_schools_province_active", "UQ_schools_code", "UX_schools_provider_source" },
        ["school_exam_offerings"] = new(StringComparer.Ordinal) { "IX_school_exam_offerings_track_active", "UQ_school_exam_offerings_school_track" }
    };

    public DbSet<AdmissionRuleSet> AdmissionRuleSets => Set<AdmissionRuleSet>();
    public DbSet<ExamTrack> ExamTracks => Set<ExamTrack>();
    public DbSet<ExamComponent> ExamComponents => Set<ExamComponent>();
    public DbSet<ExamTrackComponent> ExamTrackComponents => Set<ExamTrackComponent>();
    public DbSet<ExamComponentCurriculum> ExamComponentCurricula => Set<ExamComponentCurriculum>();
    public DbSet<PastExamPaper> PastExamPapers => Set<PastExamPaper>();
    public DbSet<LearnerAdmissionTarget> LearnerAdmissionTargets => Set<LearnerAdmissionTarget>();
    public DbSet<ExamComponentSkill> ExamComponentSkills => Set<ExamComponentSkill>();
    public DbSet<CurriculumVersion> CurriculumVersions => Set<CurriculumVersion>();
    public DbSet<CurriculumUnit> CurriculumUnits => Set<CurriculumUnit>();
    public DbSet<LearningMaterial> LearningMaterials => Set<LearningMaterial>();
    public DbSet<LessonContent> LessonContents => Set<LessonContent>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<QuestionStep> QuestionSteps => Set<QuestionStep>();
    public DbSet<AssessmentTemplate> AssessmentTemplates => Set<AssessmentTemplate>();
    public DbSet<Assessment> Assessments => Set<Assessment>();
    public DbSet<AssessmentItem> AssessmentItems => Set<AssessmentItem>();
    public DbSet<LearnerResponse> LearnerResponses => Set<LearnerResponse>();
    public DbSet<ReadinessSnapshot> ReadinessSnapshots => Set<ReadinessSnapshot>();
    public DbSet<School> Schools => Set<School>();
    public DbSet<SchoolExamOffering> SchoolExamOfferings => Set<SchoolExamOffering>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AdmissionFlowState>().ToView("academic_flows", "dbo").HasKey(x => x.Id);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ExamReadinessDbContext).Assembly);
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            var allowed = table is not null && IndexNames.TryGetValue(table, out var names) ? names : [];
            foreach (var index in entity.GetIndexes().Where(index => !allowed.Contains(index.GetDatabaseName() ?? string.Empty)).ToArray())
                entity.RemoveIndex(index);
        }
    }
}
