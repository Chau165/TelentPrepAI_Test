namespace TPAI.SharedKernel.Domain;

/// <summary>
/// Base entity with UUID identity and UTC creation timestamp.
/// </summary>
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
