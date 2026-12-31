using DbUp;
using DbUp.SqlServer;
using Microsoft.Data.SqlClient;
using System.Reflection;

namespace TPAI.Api.Migrations;

public static class DatabaseMigrator
{
    public static void Migrate(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        if (!builder.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase)
            || !builder.InitialCatalog.EndsWith("_Test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Automatic migrations are limited to an explicitly disposable local SQL Server test database.");

        int applicationTables;
        int schoolTables;
        int flowTables;
        int reviewColumns;
        int interactiveTables;
        int admissionV3Tables;
        bool journalExists;
        using (var connection = new SqlConnection(connectionString))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandTimeout = 5;
            command.CommandText = """
                SELECT DB_NAME(),
                    (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'dbo')
                        AND name NOT IN (N'academic_flows', N'school_directory_profiles', N'sysdiagrams', N'SchemaVersions',
                         N'TPAI_SqlServerSchemaVersions', N'schools', N'school_exam_offerings',
                         N'exam_track_components', N'exam_component_curricula', N'past_exam_papers',
                         N'canonical_lesson_snapshots', N'interactive_generation_jobs', N'interactive_activities',
                         N'interactive_activity_versions', N'interactive_activity_reviews', N'interactive_activity_attempts')),
                    (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'dbo')
                        AND name IN (N'schools', N'school_exam_offerings')),
                    (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'dbo')
                        AND name = N'TPAI_SqlServerSchemaVersions'),
                    (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'dbo')
                        AND name IN (N'academic_flows', N'school_directory_profiles')),
                    (SELECT COUNT(*) FROM (VALUES
                        (COL_LENGTH(N'dbo.admission_rule_sets', N'blueprint_source_type')),
                        (COL_LENGTH(N'dbo.admission_rule_sets', N'blueprint_source_evidence')),
                        (COL_LENGTH(N'dbo.admission_rule_sets', N'blueprint_source_decision')),
                        (COL_LENGTH(N'dbo.admission_rule_sets', N'blueprint_source_reviewed_by')),
                        (COL_LENGTH(N'dbo.admission_rule_sets', N'blueprint_source_reviewed_at')),
                        (COL_LENGTH(N'dbo.admission_rule_sets', N'blueprint_source_review_note')),
                        (COL_LENGTH(N'dbo.academic_flows', N'AcademicYear')),
                        (COL_LENGTH(N'dbo.school_directory_profiles', N'SourceProvider')),
                        (COL_LENGTH(N'dbo.school_directory_profiles', N'SourceUrl')),
                        (COL_LENGTH(N'dbo.school_directory_profiles', N'SourceUpdatedAt')),
                        (COL_LENGTH(N'dbo.school_directory_profiles', N'SourceVersion')),
                        (COL_LENGTH(N'dbo.school_directory_profiles', N'VerifiedBy')),
                        (COL_LENGTH(N'dbo.school_directory_profiles', N'VerifiedAt')),
                        (COL_LENGTH(N'dbo.school_directory_profiles', N'VerificationNote')),
                        (CASE WHEN COL_LENGTH(N'dbo.school_directory_profiles', N'SourceId') = 256 THEN 1 END)
                    ) AS review_columns(column_length) WHERE column_length IS NOT NULL),
                    (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'dbo')
                        AND name IN (N'canonical_lesson_snapshots', N'interactive_generation_jobs', N'interactive_activities',
                            N'interactive_activity_versions', N'interactive_activity_reviews', N'interactive_activity_attempts')),
                    (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'dbo')
                        AND name IN (N'exam_track_components', N'exam_component_curricula', N'past_exam_papers'));
                """;
            using var reader = command.ExecuteReader();
            if (!reader.Read() || !string.Equals(reader.GetString(0), builder.InitialCatalog, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Connected database does not match the configured disposable test target.");
            applicationTables = reader.GetInt32(1);
            schoolTables = reader.GetInt32(2);
            flowTables = reader.GetInt32(4);
            reviewColumns = reader.GetInt32(5);
            interactiveTables = reader.GetInt32(6);
            admissionV3Tables = reader.GetInt32(7);
            if ((applicationTables, schoolTables) is not (0, 0) and not (58, 0) and not (58, 2))
                throw new InvalidOperationException("Expected an empty database, approved 58-table test baseline, or completed additive migration; refusing SQL migration.");
            if (flowTables is not 0 and not 1 and not 2 || reviewColumns is not 0 and not 7 and not 15
                || interactiveTables is not 0 and not 6 || admissionV3Tables is not 0 and not 3)
                throw new InvalidOperationException("Schema migration 004/005/006/007 is only partially applied; inspect the database before continuing.");
            journalExists = reader.GetInt32(3) != 0;
            if ((applicationTables == 0 && (schoolTables != 0 || journalExists))
                || (applicationTables > 0 && schoolTables == 0 && journalExists)
                || (schoolTables == 2 && !journalExists))
                throw new InvalidOperationException("School offering tables and the DbUp journal are inconsistent; inspect the database before migrating.");
        }

        if (journalExists)
        {
            var recordedScripts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using var connection = new SqlConnection(connectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT ScriptName FROM dbo.TPAI_SqlServerSchemaVersions;";
            using var reader = command.ExecuteReader();
            while (reader.Read()) recordedScripts.Add(reader.GetString(0));

            var migration003 = recordedScripts.Any(name => name.EndsWith("003_academic_school_offerings.sql", StringComparison.OrdinalIgnoreCase));
            var migration004 = recordedScripts.Any(name => name.EndsWith("004_academic_flow.sql", StringComparison.OrdinalIgnoreCase));
            var migration005 = recordedScripts.Any(name => name.EndsWith("005_blueprint_review_and_subject_flows.sql", StringComparison.OrdinalIgnoreCase));
            var migration006 = recordedScripts.Any(name => name.EndsWith("006_interactive_activities.sql", StringComparison.OrdinalIgnoreCase));
            var migration007 = recordedScripts.Any(name => name.EndsWith("007_admission_architecture_v3.sql", StringComparison.OrdinalIgnoreCase));
            if ((schoolTables == 2) != migration003 ||
                (flowTables is 1 or 2) != migration004 ||
                (reviewColumns is 7 or 15) != migration005 ||
                (interactiveTables == 6) != migration006 ||
                (admissionV3Tables == 3) != migration007)
                throw new InvalidOperationException("Nhật ký migration không khớp với schema hiện có. Cần đối chiếu thủ công trước khi tiếp tục.");
        }

        if (!journalExists && applicationTables == 58 && schoolTables == 0)
        {
            using var connection = new SqlConnection(connectionString);
            connection.Open();
            using var command = new SqlCommand("SELECT COUNT(*) FROM dbo.roles", connection);
            command.CommandTimeout = 5;
            var roleCount = (int)command.ExecuteScalar()!;
            if (roleCount != 7)
                throw new InvalidOperationException("Expected the verified 7-role baseline before registering DbUp migration.");
        }
        else if (!journalExists)
        {
            throw new InvalidOperationException("An empty test database requires an approved baseline install script before applying migration 003.");
        }

        var upgrader = DeployChanges.To
            .SqlDatabase(connectionString)
            .WithScriptsEmbeddedInAssembly(
                Assembly.GetExecutingAssembly(),
                name => name.StartsWith("TPAI.Api.Migrations.SqlServer.", StringComparison.Ordinal)
                    && name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            .JournalToSqlTable("dbo", "TPAI_SqlServerSchemaVersions")
            .WithVariablesDisabled()
            .WithTransactionPerScript()
            .LogToConsole()
            .Build();

        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
            throw new InvalidOperationException("SQL Server migration failed.", result.Error);
    }
}
