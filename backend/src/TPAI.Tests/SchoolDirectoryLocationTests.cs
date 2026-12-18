using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class SchoolDirectoryLocationTests
{
    [Fact]
    public void Maps_google_location_to_independent_province_and_ward_codes()
    {
        using var document = JsonDocument.Parse("""
        {"addressComponents":[
          {"longText":"Hải Phòng","shortText":"HP","types":["administrative_area_level_1"]},
          {"longText":"Hải Dương","shortText":"Hải Dương","types":["administrative_area_level_2"]}]}
        """);

        var result = SchoolDirectory.SuggestLocation(document.RootElement);

        Assert.Equal("31", result.ProvinceCode);
        Assert.Single(result.WardCandidates);
        Assert.Equal("10525", result.WardCode);
        Assert.False(result.Ambiguous);
    }

    [Fact]
    public void Marks_multiple_ward_matches_ambiguous_and_returns_empty_for_missing_components()
    {
        using var ambiguous = JsonDocument.Parse("""
        {"addressComponents":[{"longText":"Bình Minh","shortText":"Bình Minh","types":["administrative_area_level_2"]}]}
        """);
        using var missing = JsonDocument.Parse("{}");

        var result = SchoolDirectory.SuggestLocation(ambiguous.RootElement);
        var unavailable = SchoolDirectory.SuggestLocation(missing.RootElement);

        Assert.True(result.Ambiguous);
        Assert.Null(result.WardCode);
        Assert.True(result.WardCandidates.Length > 1);
        Assert.Null(unavailable.ProvinceCode);
        Assert.Null(unavailable.WardCode);
        Assert.Empty(unavailable.WardCandidates);
    }
}
