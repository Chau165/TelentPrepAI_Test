namespace TPAI.Module.ExamReadiness.Academic;

public static class BlueprintSkillPrerequisiteResolver
{
    public static (Guid SkillId, Guid PrerequisiteSkillId)[] ResolveApprovedEdges(
        BlueprintLesson[] rows,
        IReadOnlyDictionary<Guid, Guid[]> skillIds,
        IReadOnlyCollection<(Guid SkillId, Guid PrerequisiteSkillId)> existingEdges)
    {
        var rowsById = rows.ToDictionary(row => row.Id);
        var knownEdges = existingEdges.ToList();
        var seenProposals = new HashSet<(Guid SkillId, Guid PrerequisiteSkillId)>();
        var resolved = new List<(Guid SkillId, Guid PrerequisiteSkillId)>();

        foreach (var row in rows)
        {
            foreach (var proposal in row.SkillPrerequisiteProposals)
            {
                if (proposal.Status != "APPROVED" || proposal.ReviewedBy is null || proposal.ReviewedBy == Guid.Empty ||
                    proposal.ReviewedAt is null || proposal.ReviewedAt > DateTime.UtcNow.AddMinutes(1) ||
                    string.IsNullOrWhiteSpace(proposal.Note) || string.IsNullOrWhiteSpace(proposal.Evidence))
                    throw new AcademicValidationException("Chỉ lưu skill prerequisite đã được Quản lý học thuật xác nhận cùng căn cứ.");
                if (!row.Requires.Contains(proposal.PrerequisiteLessonId) || !rowsById.TryGetValue(proposal.PrerequisiteLessonId, out var prerequisite))
                    throw new AcademicValidationException("Skill prerequisite phải thuộc một quan hệ lesson prerequisite hợp lệ.");

                var lessonSkillId = ResolveSkillId(row, proposal.SkillName, skillIds);
                var prerequisiteSkillId = ResolveSkillId(prerequisite, proposal.PrerequisiteSkillName, skillIds);
                var edge = (lessonSkillId, prerequisiteSkillId);
                if (edge.lessonSkillId == edge.prerequisiteSkillId || !seenProposals.Add(edge))
                    throw new AcademicValidationException("Skill prerequisite bị tự tham chiếu hoặc trùng lặp.");
                if (knownEdges.Contains(edge)) continue;
                if (SkillGraph.WouldCreateCycle(edge.lessonSkillId, edge.prerequisiteSkillId, knownEdges))
                    throw new AcademicValidationException("Skill prerequisite tạo chu trình trong đồ thị năng lực.");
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
