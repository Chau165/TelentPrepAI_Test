namespace TPAI.Module.ExamReadiness.Academic;

public static class BlueprintSkillPrerequisiteResolver
{
    public static string NormalizeRelationType(string? value)
    {
        var normalized = (value ?? "").Trim().ToUpperInvariant().Replace('-', '_').Replace(' ', '_');
        return normalized switch
        {
            "PREREQUISITE" or "PREREQUISITES" or "DEPENDS_ON" or "REQUIRES" or "REQUIRED" => "PREREQUISITE",
            "RELATED" or "RELATES_TO" or "EXTENDS" or "EXTEND" => "RELATED",
            "APPLIES" or "APPLIES_TO" or "APPLICATION" => "APPLIES",
            "" => "UNKNOWN",
            _ => "UNKNOWN"
        };
    }

    public static (Guid SkillId, Guid PrerequisiteSkillId)[] ResolveApprovedEdges(
        BlueprintLesson[] rows,
        IReadOnlyDictionary<Guid, Guid[]> skillIds,
        IReadOnlyCollection<(Guid SkillId, Guid PrerequisiteSkillId)> existingEdges,
        bool enforceRelationSemantics = true)
    {
        var rowsById = rows.ToDictionary(row => row.Id);
        var knownEdges = existingEdges.ToList();
        var seenProposals = new HashSet<(Guid SkillId, Guid PrerequisiteSkillId)>();
        var resolved = new List<(Guid SkillId, Guid PrerequisiteSkillId)>();
        var labels = new Dictionary<Guid, string>();

        foreach (var row in rows)
        {
            foreach (var proposal in row.SkillPrerequisiteProposals)
            {
                var relationType = NormalizeRelationType(proposal.RelationType);
                if (enforceRelationSemantics && relationType != "PREREQUISITE")
                    continue; // RELATED / APPLIES / UNKNOWN never become prerequisite edges.
                if (proposal.Status != "APPROVED" || proposal.ReviewedBy is null || proposal.ReviewedBy == Guid.Empty ||
                    proposal.ReviewedAt is null || proposal.ReviewedAt > DateTime.UtcNow.AddMinutes(1) ||
                    string.IsNullOrWhiteSpace(proposal.Note) || string.IsNullOrWhiteSpace(proposal.Evidence))
                    throw new AcademicValidationException("Chỉ lưu skill prerequisite đã được Quản lý học thuật xác nhận cùng căn cứ.");
                if (!rowsById.TryGetValue(proposal.PrerequisiteLessonId, out var prerequisite))
                    throw new AcademicValidationException("Skill prerequisite tham chiếu bài không tồn tại.");
                if (!row.Requires.Contains(proposal.PrerequisiteLessonId))
                    throw new AcademicValidationException("Skill prerequisite phải thuộc một quan hệ lesson prerequisite hợp lệ.");

                var lessonSkillId = ResolveSkillId(row, proposal.SkillName, skillIds);
                var prerequisiteSkillId = ResolveSkillId(prerequisite, proposal.PrerequisiteSkillName, skillIds);
                labels.TryAdd(lessonSkillId, proposal.SkillName.Trim());
                labels.TryAdd(prerequisiteSkillId, proposal.PrerequisiteSkillName.Trim());
                var edge = (lessonSkillId, prerequisiteSkillId);
                if (edge.lessonSkillId == edge.prerequisiteSkillId || !seenProposals.Add(edge))
                    throw new AcademicValidationException("Skill prerequisite bị tự tham chiếu hoặc trùng lặp.");
                if (knownEdges.Contains(edge)) continue;
                var cycle = SkillGraph.FindCyclePath(edge.lessonSkillId, edge.prerequisiteSkillId, knownEdges);
                if (cycle.Length > 0)
                    throw new AcademicValidationException("Skill prerequisite tạo chu trình trong đồ thị năng lực: " +
                        SkillGraph.DescribePath(cycle, id => labels.TryGetValue(id, out var label) ? label : id.ToString("D")));
                knownEdges.Add(edge);
                resolved.Add(edge);
            }
        }

        return resolved.ToArray();
    }

    private static Guid ResolveSkillId(BlueprintLesson row, string name, IReadOnlyDictionary<Guid, Guid[]> skillIds)
    {
        if (!skillIds.TryGetValue(row.Id, out var ids))
            throw new AcademicValidationException("Không tìm thấy kỹ năng của bài trong curriculum.");
        var proposals = BlueprintBook.SkillsForLesson(row);
        if (proposals.Length != ids.Length)
            throw new AcademicValidationException("Danh sách kỹ năng đã thay đổi trước khi lưu prerequisite.");
        var matches = proposals.Select((proposal, index) => (proposal, index))
            .Where(item => string.Equals(item.proposal.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (matches.Length != 1)
            throw new AcademicValidationException("Skill prerequisite phải tham chiếu duy nhất một kỹ năng trong từng bài.");
        return ids[matches[0].index];
    }
}
