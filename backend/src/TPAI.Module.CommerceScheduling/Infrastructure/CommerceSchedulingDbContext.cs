using Microsoft.EntityFrameworkCore;
using TPAI.Module.CommerceScheduling.Domain;

namespace TPAI.Module.CommerceScheduling.Infrastructure;

/// <summary>Read-only schema synchronization context. SQL Server DDL remains authoritative.</summary>
public sealed class CommerceSchedulingDbContext(DbContextOptions<CommerceSchedulingDbContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Conventions.Remove(typeof(Microsoft.EntityFrameworkCore.Metadata.Conventions.ForeignKeyIndexConvention));

    private static readonly IReadOnlyDictionary<string, HashSet<string>> IndexNames = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
    {
        ["service_packages"] = new(StringComparer.Ordinal) { "IX_packages_model_mode", "UQ_package_code_version" },
        ["service_package_benefits"] = new(StringComparer.Ordinal) { "UQ_package_benefit_type" },
        ["orders"] = new(StringComparer.Ordinal) { "IX_orders_buyer_status" },
        ["payment_transactions"] = new(StringComparer.Ordinal) { "IX_payment_order_time", "UQ_payment_idempotency", "UX_payment_external_txn", "UX_payment_order_success" },
        ["subscriptions"] = new(StringComparer.Ordinal) { "IX_subscriptions_student_status", "UQ_subscription_order" },
        ["invoices"] = new(StringComparer.Ordinal) { "UQ_invoice_number", "UQ_invoice_order" },
        ["package_entitlements"] = new(StringComparer.Ordinal) { "IX_entitlements_subscription_expiry", "UQ_entitlement_period" },
        ["rooms"] = new(StringComparer.Ordinal) { "UQ_room_code" },
        ["slots"] = new(StringComparer.Ordinal) { "IX_slots_room_time", "IX_slots_time_status" },
        ["slot_staff_assignments"] = new(StringComparer.Ordinal) { "UQ_slot_staff" },
        ["bookings"] = new(StringComparer.Ordinal) { "IX_bookings_slot_status", "IX_bookings_student_time", "UX_booking_confirmed_student_slot" },
        ["quota_ledgers"] = new(StringComparer.Ordinal) { "IX_quota_ledgers_entitlement_time", "UX_quota_one_lock", "UX_quota_one_terminal" },
        ["attendance_records"] = new(StringComparer.Ordinal) { "UQ_attendance_booking" }
    };

    public DbSet<ServicePackage> ServicePackages => Set<ServicePackage>();
    public DbSet<ServicePackageBenefit> ServicePackageBenefits => Set<ServicePackageBenefit>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<PackageEntitlement> PackageEntitlements => Set<PackageEntitlement>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<AvailabilityTemplate> AvailabilityTemplates => Set<AvailabilityTemplate>();
    public DbSet<Slot> Slots => Set<Slot>();
    public DbSet<SlotStaffAssignment> SlotStaffAssignments => Set<SlotStaffAssignment>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<QuotaLedger> QuotaLedgers => Set<QuotaLedger>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CommerceSchedulingDbContext).Assembly);
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            var allowed = table is not null && IndexNames.TryGetValue(table, out var names) ? names : [];
            foreach (var index in entity.GetIndexes().Where(index => !allowed.Contains(index.GetDatabaseName() ?? string.Empty)).ToArray())
                entity.RemoveIndex(index);
        }
    }
}
