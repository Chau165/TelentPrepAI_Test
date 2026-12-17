using TPAI.Module.CommerceScheduling.Commerce.Domain;
using TPAI.SharedKernel.Domain;

namespace TPAI.Module.CommerceScheduling.Scheduling.Domain;

public sealed class AvailabilityTemplate : BaseEntity
{
    public Guid ProviderId { get; set; }
    public Guid? RoomId { get; set; }
    public int DayOfWeek { get; set; }
    public TimeOnly StartTimeUtc { get; set; }
    public TimeOnly EndTimeUtc { get; set; }
    public string TimezoneId { get; set; } = "UTC";
    public SlotType SlotType { get; set; }
    public int Capacity { get; set; } = 1;
    public bool IsActive { get; set; } = true;
}

public sealed class Slot : BaseEntity
{
    public Guid ProviderId { get; set; }
    public Guid? RoomId { get; set; }
    public Guid? TemplateId { get; set; }
    public SlotType SlotType { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public int Capacity { get; set; } = 1;
    public int BookedCount { get; set; }
    public string Status { get; set; } = "OPEN";
    public string? MeetingUrl { get; set; }
}

public sealed class Booking
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StudentId { get; set; }
    public Guid SlotId { get; set; }
    public Guid EntitlementId { get; set; }
    public Guid? RescheduledFromBookingId { get; set; }
    public string Status { get; set; } = "CONFIRMED";
    public DateTimeOffset BookedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
