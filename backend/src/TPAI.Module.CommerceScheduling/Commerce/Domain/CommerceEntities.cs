using TPAI.SharedKernel.Domain;

namespace TPAI.Module.CommerceScheduling.Commerce.Domain;

public enum SlotType
{
    TEACHER_1_1,
    TEACHER_GROUP,
    SUPPORTER,
    HUB_SEAT,
    ONLINE_ROOM
}

public enum LedgerEntryType
{
    CREDIT,
    LOCK,
    CONSUME,
    FORFEIT,
    REFUND,
    EXPIRE,
    CONVERT
}

public sealed class ServicePackage : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ServiceModel { get; set; } = "MODEL_A";
    public string? LearningMode { get; set; }
    public Guid? ExamTrackId { get; set; }
    public string Description { get; set; } = string.Empty;
    public long PriceVnd { get; set; }
    public int VersionNo { get; set; } = 1;
    public bool IsActive { get; set; } = true;
}

public sealed class Order : BaseEntity
{
    public Guid BuyerId { get; set; }
    public Guid PackageId { get; set; }
    public long AmountVnd { get; set; }
    public string Status { get; set; } = "PENDING";
}

public sealed class Subscription : BaseEntity
{
    public Guid StudentId { get; set; }
    public Guid OrderId { get; set; }
    public string Status { get; set; } = "ACTIVE";
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class Invoice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public DateTimeOffset IssuedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PackageEntitlement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SubscriptionId { get; set; }
    public SlotType AllowedSlotType { get; set; }
    public int TotalCredits { get; set; }
    public int AvailableCredits { get; set; }
    public DateTimeOffset PeriodStart { get; set; }
    public DateTimeOffset PeriodEnd { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public bool IsExpired => ExpiresAt <= DateTimeOffset.UtcNow;
}

public sealed class QuotaLedger
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EntitlementId { get; set; }
    public Guid? BookingId { get; set; }
    public string EntryTypeCode { get; set; } = string.Empty;
    public int AvailableDelta { get; set; }
    public int ReservedDelta { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
