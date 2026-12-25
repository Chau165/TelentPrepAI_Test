using TPAI.Module.Learning.Domain;

namespace TPAI.Module.ExamReadiness.Academic;

public static class TaxonomyResolver
{
    public static KnowledgeDomain ResolveDomain(Guid subjectId, string proposedName, IReadOnlyCollection<KnowledgeDomain> candidates)
    {
        var matches = candidates.Where(domain => domain.SubjectId == subjectId &&
            string.Equals(domain.Name.Trim(), proposedName.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1)
            throw new AcademicValidationException("Domain phải khớp duy nhất một mục đã có trong danh mục của môn học. Hãy tạo hoặc chọn Domain chuẩn trước khi duyệt.");
        return matches[0];
    }

    public static KnowledgeTopic ResolveTopic(Guid domainId, string proposedName, IReadOnlyCollection<KnowledgeTopic> candidates)
    {
        var matches = candidates.Where(topic => topic.DomainId == domainId &&
            string.Equals(topic.Name.Trim(), proposedName.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1)
            throw new AcademicValidationException("Topic phải khớp duy nhất một mục đã có trong Domain chuẩn. Chương tài liệu không được tự tạo Topic.");
        return matches[0];
    }
}
