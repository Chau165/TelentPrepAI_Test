using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using TPAI.Module.CommerceScheduling.Infrastructure;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.Learning.Infrastructure;
using TPAI.Module.PlatformWorkspaces.Infrastructure;
using Xunit;

namespace TPAI.Tests;

public sealed class SqlServerModelInventoryTests
{
    private static readonly IReadOnlyDictionary<string, string[]> ExpectedTables = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [nameof(PlatformWorkspacesDbContext)] = ["users", "roles", "user_roles", "permissions", "role_permissions", "guardian_links", "guardian_consents", "staff_assignments", "handoff_alerts", "handoff_decision_logs", "session_notes", "weekly_reports", "notifications", "audit_logs", "system_settings"],
        [nameof(LearningDbContext)] = ["subjects", "knowledge_domains", "knowledge_topics", "skills", "skill_prerequisites", "learning_plans", "learning_plan_items", "learning_sessions", "mastery_records", "evidence_records", "ai_conversations", "ai_messages", "ai_usage_logs"],
        [nameof(ExamReadinessDbContext)] = ["admission_rule_sets", "exam_tracks", "exam_components", "exam_track_components", "exam_component_curricula", "past_exam_papers", "learner_admission_targets", "exam_component_skills", "curriculum_versions", "curriculum_units", "learning_materials", "lesson_contents", "questions", "question_steps", "assessment_templates", "assessments", "assessment_items", "learner_responses", "readiness_snapshots", "schools", "school_exam_offerings"],
        [nameof(CommerceSchedulingDbContext)] = ["service_packages", "service_package_benefits", "orders", "payment_transactions", "subscriptions", "invoices", "package_entitlements", "rooms", "availability_templates", "slots", "slot_staff_assignments", "bookings", "quota_ledgers", "attendance_records"]
    };

    [Fact]
    public void Four_module_models_map_all_63_tables()
    {
        const string modelOnlyConnectionString = "Server=(localdb)\\MSSQLLocalDB;Database=ModelOnly_Test;Trusted_Connection=True;TrustServerCertificate=True";
        DbContext[] contexts =
        [
            new PlatformWorkspacesDbContext(new DbContextOptionsBuilder<PlatformWorkspacesDbContext>().UseSqlServer(modelOnlyConnectionString).Options),
            new LearningDbContext(new DbContextOptionsBuilder<LearningDbContext>().UseSqlServer(modelOnlyConnectionString).Options),
            new ExamReadinessDbContext(new DbContextOptionsBuilder<ExamReadinessDbContext>().UseSqlServer(modelOnlyConnectionString).Options),
            new CommerceSchedulingDbContext(new DbContextOptionsBuilder<CommerceSchedulingDbContext>().UseSqlServer(modelOnlyConnectionString).Options)
        ];

        try
        {
            var ownership = contexts
                .SelectMany(context => context.Model.GetEntityTypes()
                    .Where(entity => !entity.IsOwned() && entity.GetViewName() is null && entity.GetTableName() is not null)
                    .Select(entity => (Module: context.GetType().Name, Table: entity.GetTableName()!)))
                .GroupBy(mapping => mapping.Table)
                .ToDictionary(group => group.Key, group => group.Select(mapping => mapping.Module).ToArray());

            var expected = ExpectedTables.SelectMany(group => group.Value.Select(table => (group.Key, Table: table))).ToArray();
            var missing = expected.Where(item => !ownership.TryGetValue(item.Table, out var owners) || !owners.Contains(item.Key)).ToArray();
            var unexpected = ownership.Keys.Except(expected.Select(item => item.Table), StringComparer.Ordinal).ToArray();
            Assert.True(ownership.Count == expected.Length && missing.Length == 0 && unexpected.Length == 0,
                $"Expected 63 module-owned mappings, found {ownership.Count}. Missing: {string.Join(", ", missing.Select(item => item.Table))}. Unexpected: {string.Join(", ", unexpected)}.");
            Assert.All(ownership, pair => Assert.Single(pair.Value));

            foreach (var context in contexts)
            foreach (var entity in context.Model.GetEntityTypes().Where(entity => entity.GetTableName() is not null))
            {
                var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema() ?? "dbo");
                var primaryKey = entity.FindPrimaryKey();
                Assert.NotNull(primaryKey);
                Assert.Equal(ExpectedPrimaryKeys.TryGetValue(table.Name, out var primaryKeyColumns) ? primaryKeyColumns : ["id"], primaryKey!.Properties.Select(property => property.GetColumnName(table)).ToArray());
            }

            Assert.Equal(63, ownership.Count);
        }
        finally
        {
            foreach (var context in contexts)
                context.Dispose();
        }
    }

    private static readonly IReadOnlyDictionary<string, string[]> ExpectedPrimaryKeys = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["system_settings"] = ["setting_key"],
        ["user_roles"] = ["user_id", "role_id"],
        ["role_permissions"] = ["role_id", "permission_id"]
    };

}
