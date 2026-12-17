namespace TPAI.Module.ExamReadiness.Academic;

/// <summary>Pure prerequisite-DAG validation (skill -> its prerequisite skills).</summary>
public static class SkillGraph
{
    /// <summary>Returns true if adding edge skillId -> prerequisiteSkillId would create a cycle.</summary>
    public static bool WouldCreateCycle(Guid skillId, Guid prerequisiteSkillId, IEnumerable<(Guid SkillId, Guid PrerequisiteSkillId)> existingEdges)
    {
        if (skillId == prerequisiteSkillId) return true;
        var adjacency = existingEdges
            .GroupBy(e => e.SkillId)
            .ToDictionary(g => g.Key, g => g.Select(e => e.PrerequisiteSkillId).ToArray());
        var visited = new HashSet<Guid>();
        var stack = new Stack<Guid>();
        stack.Push(prerequisiteSkillId);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current == skillId) return true;
            if (!visited.Add(current)) continue;
            if (adjacency.TryGetValue(current, out var next))
                foreach (var n in next) stack.Push(n);
        }
        return false;
    }
}
