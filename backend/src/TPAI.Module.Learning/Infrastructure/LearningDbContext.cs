using Microsoft.EntityFrameworkCore;
using TPAI.Module.Learning.Domain;

namespace TPAI.Module.Learning.Infrastructure;

/// <summary>Read-only schema synchronization context. SQL Server DDL remains authoritative.</summary>
public sealed class LearningDbContext(DbContextOptions<LearningDbContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Conventions.Remove(typeof(Microsoft.EntityFrameworkCore.Metadata.Conventions.ForeignKeyIndexConvention));

    private static readonly IReadOnlyDictionary<string, HashSet<string>> IndexNames = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
    {
        ["subjects"] = new(StringComparer.Ordinal) { "UQ_subjects_code" },
        ["knowledge_domains"] = new(StringComparer.Ordinal) { "IX_domain_subject", "UQ_domain_subject_code" },
        ["knowledge_topics"] = new(StringComparer.Ordinal) { "IX_topic_domain", "UQ_topic_domain_code" },
        ["skills"] = new(StringComparer.Ordinal) { "IX_skills_topic", "UQ_skills_code" },
        ["skill_prerequisites"] = new(StringComparer.Ordinal) { "IX_skill_prereq_skill", "UQ_skill_prerequisite" },
        ["learning_plans"] = new(StringComparer.Ordinal) { "UQ_plan_target_version", "UX_target_active_learning_plan" },
        ["learning_plan_items"] = new(StringComparer.Ordinal) { "IX_plan_items_status", "UQ_plan_item_order" },
        ["learning_sessions"] = new(StringComparer.Ordinal) { "IX_learning_sessions_student_started" },
        ["mastery_records"] = new(StringComparer.Ordinal) { "UQ_mastery_student_skill" },
        ["evidence_records"] = new(StringComparer.Ordinal) { "IX_evidence_student_skill_time" },
        ["ai_conversations"] = new(StringComparer.Ordinal) { "IX_ai_conversations_student_time" },
        ["ai_messages"] = new(StringComparer.Ordinal) { "IX_ai_messages_conversation_time", "UQ_ai_message_order" },
        ["ai_usage_logs"] = new(StringComparer.Ordinal) { "IX_ai_usage_conversation_time" }
    };

    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<KnowledgeDomain> KnowledgeDomains => Set<KnowledgeDomain>();
    public DbSet<KnowledgeTopic> KnowledgeTopics => Set<KnowledgeTopic>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<SkillPrerequisite> SkillPrerequisites => Set<SkillPrerequisite>();
    public DbSet<LearningPlan> LearningPlans => Set<LearningPlan>();
    public DbSet<LearningPlanItem> LearningPlanItems => Set<LearningPlanItem>();
    public DbSet<LearningSession> LearningSessions => Set<LearningSession>();
    public DbSet<MasteryRecord> MasteryRecords => Set<MasteryRecord>();
    public DbSet<EvidenceRecord> EvidenceRecords => Set<EvidenceRecord>();
    public DbSet<AiConversation> AiConversations => Set<AiConversation>();
    public DbSet<AiMessage> AiMessages => Set<AiMessage>();
    public DbSet<AiUsageLog> AiUsageLogs => Set<AiUsageLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LearningDbContext).Assembly);
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            var allowed = table is not null && IndexNames.TryGetValue(table, out var names) ? names : [];
            foreach (var index in entity.GetIndexes().Where(index => !allowed.Contains(index.GetDatabaseName() ?? string.Empty)).ToArray())
                entity.RemoveIndex(index);
        }
    }
}
