using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.Learning.Domain;
using Xunit;

namespace TPAI.Tests;

public sealed class Phase2TaxonomyAndVerificationTests
{
    [Fact]
    public void TaxonomyContract_RejectsDriftDuplicatesParentsAndInventedIds()
    {
        var subjId = Guid.NewGuid();
        var domElec = new KnowledgeDomain { Id = Guid.NewGuid(), SubjectId = subjId, Code = "ELEC", Name = "Điện học" };
        var domOther = new KnowledgeDomain { Id = Guid.NewGuid(), SubjectId = subjId, Code = "OPT", Name = "Quang học" };
        var topOhm = new KnowledgeTopic { Id = Guid.NewGuid(), DomainId = domElec.Id, Code = "OHM", Name = "Định luật Ohm" };
        var skillOhm = new Skill { Id = Guid.NewGuid(), TopicId = topOhm.Id, Code = "OHM_1", Name = "Vận dụng định luật Ohm", IsActive = true };

        var okEntry = new TaxonomyMappingEntry(
            "ex-a", "ch_ohm", domElec.Id, topOhm.Id, [skillOhm.Id],
            TaxonomyMappingProvenance.APPROVED, "tax-2026-v1", TaxonomyMappingContract.CurrentMappingVersion, 1.0, "Approved by reviewer.");
        Assert.True(TaxonomyMappingContract.Validate([okEntry], [domElec, domOther], [topOhm], [skillOhm], "tax-2026-v1", true).Valid);

        // Invented GUID rejected
        var fakeEntry = okEntry with { SkillIds = [Guid.NewGuid()] };
        var fakeRes = TaxonomyMappingContract.Validate([fakeEntry], [domElec], [topOhm], [skillOhm], "tax-2026-v1");
        Assert.False(fakeRes.Valid);
        Assert.Contains(fakeRes.Violations, v => v.Code == "UNKNOWN_OR_INACTIVE_SKILL");

        // Parent domain mismatch rejected
        var wrongParent = okEntry with { DomainId = domOther.Id };
        Assert.Contains(TaxonomyMappingContract.Validate([wrongParent], [domElec, domOther], [topOhm], [skillOhm], "tax-2026-v1").Violations,
            v => v.Code == "DOMAIN_PARENT_MISMATCH");

        // Taxonomy version drift rejected
        Assert.Contains(TaxonomyMappingContract.Validate([okEntry], [domElec], [topOhm], [skillOhm], "tax-2027-v2").Violations,
            v => v.Code == "TAXONOMY_VERSION_DRIFT");

        // Duplicate active skill names in same topic rejected
        var skillDup = new Skill { Id = Guid.NewGuid(), TopicId = topOhm.Id, Code = "OHM_DUP", Name = "Vận dụng định luật Ohm", IsActive = true };
        Assert.Contains(TaxonomyMappingContract.Validate([okEntry], [domElec], [topOhm], [skillOhm, skillDup], "tax-2026-v1").Violations,
            v => v.Code == "DUPLICATE_SKILL_NAME");

        // Unapproved mapping blocks when requireAllApproved=true
        var inferred = okEntry with { Provenance = TaxonomyMappingProvenance.INFERRED_PENDING_REVIEW };
        Assert.Contains(TaxonomyMappingContract.Validate([inferred], [domElec], [topOhm], [skillOhm], "tax-2026-v1", true).Violations,
            v => v.Code == "REQUIRED_MAPPING_NOT_APPROVED");
    }

    [Fact]
    public void VerificationReceipts_DetectTamperingAndEnforceSourceEvidence()
    {
        var itemId = Guid.NewGuid();
        var contentHash = new string('a', 64);
        var pdfSha = "f247bc5b729f38de98f92a26036acfbd130213b4e413afa2d8924e49460a81b2";

        var receipt = TaxonomyMappingContract.ComputeVerificationReceiptHash(
            itemId, contentHash, AcademicVerificationStatus.VERIFIED, "VERIFIED_EXACT", "oracle-v2", pdfSha);
        Assert.Equal(64, receipt.Length);
        Assert.True(TaxonomyMappingContract.VerifyReceiptHash(
            receipt, itemId, contentHash, AcademicVerificationStatus.VERIFIED, "VERIFIED_EXACT", "oracle-v2", pdfSha));

        // Tampered content hash, PDF SHA, or source evidence status fails verification
        Assert.False(TaxonomyMappingContract.VerifyReceiptHash(
            receipt, itemId, new string('b', 64), AcademicVerificationStatus.VERIFIED, "VERIFIED_EXACT", "oracle-v2", pdfSha));
        Assert.False(TaxonomyMappingContract.VerifyReceiptHash(
            receipt, itemId, contentHash, AcademicVerificationStatus.VERIFIED, "MISSING_ANCHOR", "oracle-v2", pdfSha));
        Assert.False(TaxonomyMappingContract.VerifyReceiptHash(
            receipt, itemId, contentHash, AcademicVerificationStatus.VERIFIED, "VERIFIED_EXACT", "oracle-v2", new string('c', 64)));

        // Math C & Physics E/F exact checks + negative override refusal
        var mathC = AcademicVerificationEngine.VerifyLinearSystem2x2(itemId, 2, 3, 210, 3, 2, 240, 60, 30);
        Assert.Equal(AcademicVerificationStatus.VERIFIED, mathC.Status);
        var physE = AcademicVerificationEngine.VerifyElectricEnergy(Guid.NewGuid(), 100, 3, 0.3m, 1_080_000m);
        Assert.Equal(AcademicVerificationStatus.VERIFIED, physE.Status);
        var physF = AcademicVerificationEngine.VerifyElectricPower(Guid.NewGuid(), 12, 2, 24, "W");
        Assert.Equal(AcademicVerificationStatus.VERIFIED, physF.Status);

        var wrongF = AcademicVerificationEngine.VerifyElectricPower(Guid.NewGuid(), 12, 2, 24, "kW");
        Assert.Equal(AcademicVerificationStatus.INCORRECT, wrongF.Status);
        var store = new InMemoryAcademicVerificationAuditStore();
        store.AppendVerification(wrongF);
        Assert.Throws<InvalidOperationException>(() => store.AppendOverride(new AcademicHumanOverride(
            Guid.NewGuid(), wrongF.ItemId, wrongF.ContentHash, Guid.NewGuid(), "SUPPORTED", "Force approve", "doc", "p4", "P=24 W", DateTime.UtcNow)));
    }
}
