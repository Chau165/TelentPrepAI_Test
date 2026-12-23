using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.Learning.Domain;
using TPAI.Module.Learning.Infrastructure;

namespace TPAI.Module.ExamReadiness.Academic;

public sealed record PrerequisiteCycleStep(Guid SkillId, string Label);

public sealed record PrerequisiteWriteOutcome(
    bool Success,
    int StatusCode,
    string Code,
    string Message,
    SkillPrerequisite? Link = null,
    PrerequisiteCycleStep[]? CyclePath = null,
    Guid[]? TopologicalOrder = null);

/// <summary>
/// Writes hard prerequisite edges inside a serializable transaction with row locks on both
/// skills, so concurrent requests cannot jointly introduce a cycle or a duplicate edge.
/// Non-prerequisite relation semantics (RELATED/APPLIES/UNKNOWN) never enter this DAG.
/// </summary>
public static class SkillPrerequisiteWriter
{
    private const int MaxDeadlockRetries = 3;

    public static async Task<PrerequisiteWriteOutcome> AddAsync(LearningDbContext db, Guid skillId,
        Guid prerequisiteSkillId, decimal minMasteryThreshold, CancellationToken ct)
    {
        if (minMasteryThreshold is < 0 or > 100)
            return Fail(422, "VALIDATION", "minMasteryThreshold phải thuộc 0..100 (CK_prereq_threshold).");

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                if (db.Database.IsSqlServer())
                {
                    // Deterministic lock order plus HOLDLOCK prevents two concurrent opposite edges
                    // (A requires B and B requires A) from both observing an empty graph.
                    var lockOrder = new[] { skillId, prerequisiteSkillId }.OrderBy(id => id).ToArray();
                    foreach (var locked in lockOrder)
                        await db.Database.ExecuteSqlRawAsync(
                            "SELECT 1 FROM dbo.skills WITH (UPDLOCK, HOLDLOCK) WHERE id = {0}",
                            new object[] { locked }, ct);
                }

                var skills = await db.Skills.AsNoTracking()
                    .Where(s => s.Id == skillId || s.Id == prerequisiteSkillId)
                    .Select(s => new { s.Id, s.Name }).ToListAsync(ct);
                if (skills.All(s => s.Id != skillId))
                    return Fail(404, "NOT_FOUND", "Kỹ năng không tồn tại.");
                if (skills.All(s => s.Id != prerequisiteSkillId))
                    return Fail(422, "VALIDATION", "prerequisiteSkillId không tồn tại.");

                var edges = await db.SkillPrerequisites.AsNoTracking()
                    .Select(p => new { p.SkillId, p.PrerequisiteSkillId }).ToListAsync(ct);
                if (edges.Any(e => e.SkillId == skillId && e.PrerequisiteSkillId == prerequisiteSkillId))
                    return Fail(409, "PREREQUISITE_EXISTS", "Quan hệ tiên quyết đã tồn tại.");

                var cycle = SkillGraph.FindCyclePath(skillId, prerequisiteSkillId,
                    edges.Select(e => (e.SkillId, e.PrerequisiteSkillId)));
                if (cycle.Length > 0)
                {
                    var pathIds = cycle.Distinct().ToArray();
                    var names = await db.Skills.AsNoTracking().Where(s => pathIds.Contains(s.Id))
                        .ToDictionaryAsync(s => s.Id, s => s.Name, ct);
                    var steps = cycle.Select(id => new PrerequisiteCycleStep(id,
                        names.TryGetValue(id, out var name) && !string.IsNullOrWhiteSpace(name) ? name : id.ToString("D"))).ToArray();
                    var text = SkillGraph.DescribePath(cycle, id => names.TryGetValue(id, out var name) ? name : id.ToString("D"));
                    return new PrerequisiteWriteOutcome(false, 422, "PREREQUISITE_CYCLE",
                        "Quan hệ tiên quyết này tạo chu trình (DAG bị vi phạm): " + text,
                        CyclePath: steps);
                }

                var link = new SkillPrerequisite
                {
                    Id = Guid.NewGuid(),
                    SkillId = skillId,
                    PrerequisiteSkillId = prerequisiteSkillId,
                    MinMasteryThreshold = minMasteryThreshold,
                    CreatedAt = DateTime.UtcNow
                };
                db.SkillPrerequisites.Add(link);
                await db.SaveChangesAsync(ct);

                var allEdges = edges.Select(e => (e.SkillId, e.PrerequisiteSkillId))
                    .Append((skillId, prerequisiteSkillId)).ToArray();
                var allSkillIds = await db.Skills.AsNoTracking().Select(s => s.Id).ToListAsync(ct);
                var order = SkillGraph.TopologicalOrder(allSkillIds, allEdges)
                    ?? throw new AcademicValidationException("Đồ thị kỹ năng có chu trình sau khi ghi.");
                await tx.CommitAsync(ct);
                return new PrerequisiteWriteOutcome(true, 201, "CREATED",
                    "Đã thêm quan hệ tiên quyết.", link, [], order);
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                db.ChangeTracker.Clear();
                return Fail(409, "PREREQUISITE_EXISTS", "Quan hệ tiên quyết đã tồn tại.");
            }
            catch (SqlException ex) when (ex.Number == 1205 && attempt < MaxDeadlockRetries)
            {
                db.ChangeTracker.Clear();
                await Task.Delay(25 * (attempt + 1), ct);
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                db.ChangeTracker.Clear();
                return Fail(409, "PREREQUISITE_EXISTS", "Quan hệ tiên quyết đã tồn tại.");
            }
        }
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };

    private static PrerequisiteWriteOutcome Fail(int status, string code, string message) =>
        new(false, status, code, message);
}
