using System.Security.Cryptography;
using System.Text;
using TPAI.Module.Learning.Domain;

namespace TPAI.Module.ExamReadiness.Academic;

public enum TaxonomyMappingProvenance
{
    APPROVED,
    INFERRED_PENDING_REVIEW,
    UNMAPPED,
    CONFLICT
}

public sealed record TaxonomyMappingEntry(
    string SourceItemId,
    string ChapterId,
    Guid? DomainId,
    Guid? TopicId,
    IReadOnlyList<Guid> SkillIds,
    TaxonomyMappingProvenance Provenance,
    string TaxonomyVersion,
    string MappingVersion,
    double Confidence,
    string Evidence);

public sealed record TaxonomyMappingViolation(string Code, string SourceItemId, string Detail);

public sealed record TaxonomyMappingValidationResult(
    bool Valid,
    string ExpectedTaxonomyVersion,
    IReadOnlyList<TaxonomyMappingViolation> Violations);

/// <summary>
/// Validates versioned source -> chapter -> domain -> topic -> skill mappings against
/// real Academic Manager entities (KnowledgeDomain, KnowledgeTopic, Skill).
/// Never fabricates GUIDs and blocks publication on unapproved/conflicting required mappings.
/// </summary>
public static class TaxonomyMappingContract
{
    public const string CurrentMappingVersion = "taxonomy-mapping-v1";

    public static TaxonomyMappingValidationResult Validate(
        IReadOnlyList<TaxonomyMappingEntry> entries,
        IReadOnlyCollection<KnowledgeDomain> domains,
        IReadOnlyCollection<KnowledgeTopic> topics,
        IReadOnlyCollection<Skill> skills,
        string expectedTaxonomyVersion,
        bool requireAllApproved = false)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var domainById = domains.ToDictionary(d => d.Id);
        var topicById = topics.ToDictionary(t => t.Id);
        var skillById = skills.Where(s => s.IsActive).ToDictionary(s => s.Id);
        var duplicateSkillNames = skills
            .Where(s => s.IsActive)
            .GroupBy(s => (s.TopicId, Name: s.Name.Trim().ToUpperInvariant()))
            .Where(g => g.Count() > 1)
            .SelectMany(g => g.Select(s => s.Id))
            .ToHashSet();

        var violations = new List<TaxonomyMappingViolation>();
        foreach (var e in entries)
        {
            if (!string.Equals(e.TaxonomyVersion, expectedTaxonomyVersion, StringComparison.Ordinal))
            {
                violations.Add(new("TAXONOMY_VERSION_DRIFT", e.SourceItemId,
                    $"Mapping taxonomy version '{e.TaxonomyVersion}' != '{expectedTaxonomyVersion}'."));
            }

            if (e.Provenance == TaxonomyMappingProvenance.CONFLICT)
            {
                violations.Add(new("MAPPING_CONFLICT", e.SourceItemId, e.Evidence));
                continue;
            }

            if (e.Provenance == TaxonomyMappingProvenance.APPROVED)
            {
                if (e.SkillIds.Count == 0)
                    violations.Add(new("EMPTY_APPROVED_SKILLS", e.SourceItemId, "APPROVED mapping must reference at least one real Skill ID."));

                foreach (var sid in e.SkillIds)
                {
                    if (!skillById.TryGetValue(sid, out var skill))
                    {
                        violations.Add(new("UNKNOWN_OR_INACTIVE_SKILL", e.SourceItemId, $"Skill ID '{sid}' does not exist or is inactive."));
                        continue;
                    }
                    if (duplicateSkillNames.Contains(sid))
                        violations.Add(new("DUPLICATE_SKILL_NAME", e.SourceItemId, $"Skill '{skill.Name}' collides with another active skill in topic '{skill.TopicId}'."));

                    if (e.TopicId.HasValue && skill.TopicId != e.TopicId.Value)
                        violations.Add(new("TOPIC_PARENT_MISMATCH", e.SourceItemId, $"Skill '{sid}' belongs to topic '{skill.TopicId}', not '{e.TopicId.Value}'."));

                    if (topicById.TryGetValue(skill.TopicId, out var topic) && e.DomainId.HasValue && topic.DomainId != e.DomainId.Value)
                        violations.Add(new("DOMAIN_PARENT_MISMATCH", e.SourceItemId, $"Topic '{topic.Id}' belongs to domain '{topic.DomainId}', not '{e.DomainId.Value}'."));

                    if (e.DomainId.HasValue && !domainById.ContainsKey(e.DomainId.Value))
                        violations.Add(new("UNKNOWN_DOMAIN", e.SourceItemId, $"Domain ID '{e.DomainId.Value}' does not exist."));
                }
            }
            else if (requireAllApproved)
            {
                violations.Add(new("REQUIRED_MAPPING_NOT_APPROVED", e.SourceItemId,
                    $"Mapping provenance is '{e.Provenance}'; publication requires APPROVED."));
            }
        }

        return new(violations.Count == 0, expectedTaxonomyVersion, violations);
    }

    public static string ComputeVerificationReceiptHash(
        Guid itemId,
        string contentHash,
        AcademicVerificationStatus machineStatus,
        string sourceEvidenceStatus,
        string verifierVersion,
        string sourcePdfSha256)
    {
        var raw = $"{itemId:D}|{contentHash.ToLowerInvariant()}|{machineStatus}|{sourceEvidenceStatus}|{verifierVersion}|{sourcePdfSha256.ToLowerInvariant()}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
    }

    public static bool VerifyReceiptHash(
        string providedReceiptHash,
        Guid itemId,
        string contentHash,
        AcademicVerificationStatus machineStatus,
        string sourceEvidenceStatus,
        string verifierVersion,
        string sourcePdfSha256)
    {
        if (string.IsNullOrWhiteSpace(providedReceiptHash) || providedReceiptHash.Length != 64)
            return false;
        var expected = ComputeVerificationReceiptHash(
            itemId, contentHash, machineStatus, sourceEvidenceStatus, verifierVersion, sourcePdfSha256);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(providedReceiptHash.ToLowerInvariant()),
            Encoding.ASCII.GetBytes(expected));
    }
}
