using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public class AcademicWorkflowTests
{
    [Theory]
    [InlineData("DRAFT", 2, 0, false)]
    [InlineData("PUBLISHED", 0, 0, false)]
    [InlineData("PUBLISHED", 2, 1, false)]
    [InlineData("PUBLISHED", 2, 0, true)]
    public void Student_release_requires_explicit_publication_and_complete_program(string status, int offerings, int blockers, bool expected)
        => Assert.Equal(expected, AcademicEndpoints.StudentVisible(status, offerings, blockers));

    [Fact]
    public void Student_lesson_excludes_internal_review_metadata()
        => Assert.Equal("Nội dung", AcademicEndpoints.StudentBody("""{"body":"Nội dung","reviewedBy":"private"}"""));
}
