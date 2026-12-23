namespace TPAI.Module.ExamReadiness.Academic;

/// <summary>Pure prerequisite-DAG validation (skill -> its prerequisite skills).</summary>
public static class SkillGraph
{
    /// <summary>Returns true if adding edge skillId -> prerequisiteSkillId would create a cycle.</summary>
    public static bool WouldCreateCycle(Guid skillId, Guid prerequisiteSkillId, IEnumerable<(Guid SkillId, Guid PrerequisiteSkillId)> existingEdges)
    {
        if (skillId == prerequisiteSkillId) return true;
        var adjacency = BuildAdjacency(existingEdges);
        return Path(prerequisiteSkillId, skillId, adjacency).Length > 0;
    }

    /// <summary>Returns the cycle path including the newly proposed edge, or an empty array when acyclic.</summary>
    public static Guid[] FindCyclePath(Guid skillId, Guid prerequisiteSkillId,
        IEnumerable<(Guid SkillId, Guid PrerequisiteSkillId)> existingEdges)
    {
        if (skillId == prerequisiteSkillId) return [skillId, skillId];
        var adjacency = BuildAdjacency(existingEdges);
        var path = Path(prerequisiteSkillId, skillId, adjacency);
        return path.Length == 0 ? [] : [skillId, .. path];
    }

    /// <summary>Topological order (prerequisites first). Returns null when the graph contains a cycle.</summary>
    public static Guid[]? TopologicalOrder(IEnumerable<Guid> nodes,
        IEnumerable<(Guid SkillId, Guid PrerequisiteSkillId)> edges)
    {
        var all = nodes.Concat(edges.SelectMany(e => new[] { e.SkillId, e.PrerequisiteSkillId })).Distinct().ToArray();
        var adjacency = BuildAdjacency(edges);
        var visited = new Dictionary<Guid, int>();
        var order = new List<Guid>();
        bool Visit(Guid node)
        {
            if (visited.TryGetValue(node, out var state)) return state != 1;
            visited[node] = 1;
            if (adjacency.TryGetValue(node, out var next))
                foreach (var dependency in next)
                    if (!Visit(dependency)) return false;
            visited[node] = 2;
            order.Add(node);
            return true;
        }
        foreach (var node in all)
            if (!Visit(node)) return null;
        return order.ToArray();
    }

    public static string DescribePath(IReadOnlyList<Guid> path, Func<Guid, string>? label = null)
    {
        if (path.Count == 0) return "";
        label ??= id => id.ToString("D");
        return string.Join(" → ", path.Select(label));
    }

    private static Dictionary<Guid, Guid[]> BuildAdjacency(IEnumerable<(Guid SkillId, Guid PrerequisiteSkillId)> edges) =>
        edges.GroupBy(e => e.SkillId)
            .ToDictionary(g => g.Key, g => g.Select(e => e.PrerequisiteSkillId).Distinct().ToArray());

    private static Guid[] Path(Guid start, Guid target, Dictionary<Guid, Guid[]> adjacency)
    {
        // Iterative DFS with parent tracking for a deterministic, human-readable cycle path.
        var parent = new Dictionary<Guid, Guid>();
        var visited = new HashSet<Guid>();
        var stack = new Stack<Guid>();
        stack.Push(start);
        visited.Add(start);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current == target)
            {
                var result = new List<Guid>();
                for (var node = current; ; node = parent[node])
                {
                    result.Add(node);
                    if (node == start) break;
                }
                result.Reverse();
                return result.ToArray();
            }
            if (!adjacency.TryGetValue(current, out var next)) continue;
            foreach (var dependency in next)
            {
                if (!visited.Add(dependency)) continue;
                parent[dependency] = current;
                stack.Push(dependency);
            }
        }
        return [];
    }
}
