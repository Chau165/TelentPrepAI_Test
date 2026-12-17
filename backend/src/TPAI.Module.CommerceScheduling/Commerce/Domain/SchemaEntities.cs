namespace TPAI.Module.CommerceScheduling.Domain;

public sealed class ServicePackage
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string ServiceModel { get; set; } = null!;
    public string LearningMode { get; set; } = null!;
    public Guid? ExamTrackId { get; set; }
    public string? Description { get; set; }
    public long PriceVnd { get; set; }
    public int DurationDays { get; set; }
    public int? AiRequestsPerWeek { get; set; }
    public int VersionNo { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class ServicePackageBenefit
{
    public Guid Id { get; set; }
    public Guid PackageId { get; set; }
    public string SlotType { get; set; } = null!;
    public int TotalCredits { get; set; }
    public int? CreditsPerWeek { get; set; }
}

public sealed class Order
{
    public Guid Id { get; set; }
    public Guid BuyerId { get; set; }
    public Guid PackageId { get; set; }
    public long AmountVnd { get; set; }
    public string Status { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}

public sealed class PaymentTransaction
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public string Provider { get; set; } = null!;
    public string? ExternalTransactionId { get; set; }
    public string IdempotencyKey { get; set; } = null!;
    public long AmountVnd { get; set; }
    public string Status { get; set; } = null!;
    public DateTime AttemptedAt { get; set; }
    public DateTime? SettledAt { get; set; }
    public string? FailureReason { get; set; }
}

public sealed class Subscription
{
    public Guid Id { get; set; }
    public Guid? StudentId { get; set; }
    public Guid OrderId { get; set; }
    public Guid? ReplacesSubscriptionId { get; set; }
    public string Status { get; set; } = null!;
    public DateTime? StartsAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class Invoice
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public string InvoiceNumber { get; set; } = null!;
    public DateTime IssuedAt { get; set; }
}

public sealed class PackageEntitlement
{
    public Guid Id { get; set; }
    public Guid SubscriptionId { get; set; }
    public string AllowedSlotType { get; set; } = null!;
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public int TotalCredits { get; set; }
    public DateTime ExpiresAt { get; set; }
}

public sealed class Room
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? Address { get; set; }
    public int Capacity { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class AvailabilityTemplate
{
    public Guid Id { get; set; }
    public Guid? ProviderId { get; set; }
    public Guid? RoomId { get; set; }
    public byte DayOfWeek { get; set; }
    public TimeOnly StartTimeLocal { get; set; }
    public TimeOnly EndTimeLocal { get; set; }
    public string TimezoneId { get; set; } = null!;
    public string SlotType { get; set; } = null!;
    public int Capacity { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class Slot
{
    public Guid Id { get; set; }
    public Guid? RoomId { get; set; }
    public Guid? TemplateId { get; set; }
    public string SlotType { get; set; } = null!;
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public int Capacity { get; set; }
    public string Status { get; set; } = null!;
    public string? MeetingUrl { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class SlotStaffAssignment
{
    public Guid Id { get; set; }
    public Guid SlotId { get; set; }
    public Guid StaffId { get; set; }
    public string StaffRole { get; set; } = null!;
    public DateTime AssignedAt { get; set; }
}

public sealed class Booking
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid SlotId { get; set; }
    public Guid EntitlementId { get; set; }
    public Guid? RescheduledFromBookingId { get; set; }
    public string Status { get; set; } = null!;
    public string? CancellationReason { get; set; }
    public DateTime? CancelledAt { get; set; }
    public DateTime BookedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class QuotaLedger
{
    public Guid Id { get; set; }
    public Guid EntitlementId { get; set; }
    public Guid? BookingId { get; set; }
    public string EntryType { get; set; } = null!;
    public int AvailableDelta { get; set; }
    public int ReservedDelta { get; set; }
    public string Reason { get; set; } = null!;
    public Guid? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class AttendanceRecord
{
    public Guid Id { get; set; }
    public Guid BookingId { get; set; }
    public Guid RecordedBy { get; set; }
    public string AttendanceStatus { get; set; } = null!;
    public DateTime? CheckedInAt { get; set; }
    public DateTime? CheckedOutAt { get; set; }
    public string? Notes { get; set; }
    public DateTime RecordedAt { get; set; }
}
