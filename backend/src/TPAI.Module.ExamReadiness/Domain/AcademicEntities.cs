namespace TPAI.Module.ExamReadiness.Domain;

public sealed class School
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? ProvinceCode { get; set; }
    public string? Address { get; set; }
    public string? SchoolType { get; set; }
    public string? ManagingAuthority { get; set; }
    public string LevelCode { get; set; } = "OTHER";
    public string Verification { get; set; } = "UNVERIFIED";
    public string? SourceId { get; set; }
    public string? SourceProvider { get; set; }
    public string? SourceUrl { get; set; }
    public DateOnly? SourceUpdatedAt { get; set; }
    public string? SourceVersion { get; set; }
    public string? WardCode { get; set; }
    public Guid? VerifiedBy { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public string? VerificationNote { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class SchoolExamOffering
{
    public Guid Id { get; set; }
    public Guid SchoolId { get; set; }
    public Guid ExamTrackId { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}
