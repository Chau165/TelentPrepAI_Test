using TPAI.Module.ExamReadiness.Academic;

namespace TPAI.Tests;

internal static class ReviewedFixture
{
    public static BlueprintClaimEvidence WithException(this BlueprintClaimEvidence claim) => claim with
    {
        VerificationStatus = "HUMAN_EXCEPTION",
        ReviewHistory = [new ClaimReviewHistory(claim.ReviewedAt!.Value, claim.ReviewedBy,
            claim.ReviewerDecision, claim.Note, claim.Origin, "HUMAN_EXCEPTION")]
    };
}
