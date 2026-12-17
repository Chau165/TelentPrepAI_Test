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
