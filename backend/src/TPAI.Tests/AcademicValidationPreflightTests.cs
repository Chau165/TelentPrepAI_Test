using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class AcademicValidationPreflightTests
{
    [Fact]
    public void Unexpected_verifier_endpoint_fails_before_dispatch()
    {
        var options = new NineRouterOptions
        {
            BaseUrl = "http://127.0.0.1:20128/v1",
            ExpectedBaseUrl = "http://127.0.0.1:20129/v1",
            RequireExpectedBaseUrl = true
        };

        Assert.Contains("unexpected verifier endpoint", AcademicValidationPreflight.ValidateVerifierEndpoint(options));
        Assert.False(AcademicValidationPreflight.SameEndpoint(options.BaseUrl, options.ExpectedBaseUrl));
    }

    [Fact]
    public void Missing_expected_endpoint_fails_closed_when_required()
    {
        var options = new NineRouterOptions { BaseUrl = "http://127.0.0.1:20129/v1", RequireExpectedBaseUrl = true };

        Assert.Contains("incomplete", AcademicValidationPreflight.ValidateVerifierEndpoint(options));
    }

    [Fact]
    public void Unexpected_database_fails_before_dispatch()
    {
        var options = new AcademicValidationPreflightOptions
        {
            RequireDatabaseMatch = true,
            ExpectedDatabaseName = "TalentPrepAI_MF1_c28_Replay_Test"
        };

        Assert.Contains("unexpected database", AcademicValidationPreflight.ValidateDatabase("TalentPrepAI_Review_3NF", options));
        Assert.Null(AcademicValidationPreflight.ValidateDatabase("TalentPrepAI_MF1_c28_Replay_Test", options));
    }
}
