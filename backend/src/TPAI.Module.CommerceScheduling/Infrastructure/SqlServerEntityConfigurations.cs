using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TPAI.Module.CommerceScheduling.Domain;

namespace TPAI.Module.CommerceScheduling.Infrastructure;

internal sealed class ServicePackageConfiguration : IEntityTypeConfiguration<ServicePackage>
{
    public void Configure(EntityTypeBuilder<ServicePackage> builder)
    {
        builder.ToTable("service_packages", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_package_ai_quota", @"([ai_requests_per_week] IS NULL OR [ai_requests_per_week]>=(0))");
            table.HasCheckConstraint("CK_package_duration", @"([duration_days]>(0))");
            table.HasCheckConstraint("CK_package_mode", @"([learning_mode]='HYBRID' OR [learning_mode]='HUB' OR [learning_mode]='HOME')");
            table.HasCheckConstraint("CK_package_price", @"([price_vnd]>=(0))");
            table.HasCheckConstraint("CK_package_model", @"([service_model]='MODEL_B' OR [service_model]='MODEL_A')");
            table.HasCheckConstraint("CK_package_version", @"([version_no]>(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_service_packages");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Name).HasColumnName("name").HasColumnType("nvarchar(200)").IsRequired(true);
        builder.Property(x => x.Name).HasMaxLength(200).IsUnicode(true);
        builder.Property(x => x.ServiceModel).HasColumnName("service_model").HasColumnType("varchar(12)").IsRequired(true);
        builder.Property(x => x.ServiceModel).HasMaxLength(12).IsUnicode(false);
        builder.Property(x => x.LearningMode).HasColumnName("learning_mode").HasColumnType("varchar(12)").IsRequired(true);
        builder.Property(x => x.LearningMode).HasMaxLength(12).IsUnicode(false);
        builder.Property(x => x.ExamTrackId).HasColumnName("exam_track_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.Description).HasColumnName("description").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.PriceVnd).HasColumnName("price_vnd").HasColumnType("bigint").IsRequired(true);
        builder.Property(x => x.DurationDays).HasColumnName("duration_days").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.AiRequestsPerWeek).HasColumnName("ai_requests_per_week").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.VersionNo).HasColumnName("version_no").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.VersionNo).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "Code", "VersionNo" }).HasDatabaseName("UQ_package_code_version").IsUnique();
        builder.HasIndex(new[] { "ServiceModel", "LearningMode", "IsActive" }).HasDatabaseName("IX_packages_model_mode");
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_packages_model_mode", "UQ_package_code_version" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class ServicePackageBenefitConfiguration : IEntityTypeConfiguration<ServicePackageBenefit>
{
    public void Configure(EntityTypeBuilder<ServicePackageBenefit> builder)
    {
        builder.ToTable("service_package_benefits", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_benefit_weekly", @"([credits_per_week] IS NULL OR [credits_per_week]>=(0))");
            table.HasCheckConstraint("CK_benefit_type", @"([slot_type]='ONLINE_ROOM' OR [slot_type]='HUB_SEAT' OR [slot_type]='SUPPORTER' OR [slot_type]='TEACHER_GROUP' OR [slot_type]='TEACHER_1_1')");
            table.HasCheckConstraint("CK_benefit_total", @"([total_credits]>=(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_package_benefits");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.PackageId).HasColumnName("package_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.SlotType).HasColumnName("slot_type").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.SlotType).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.TotalCredits).HasColumnName("total_credits").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.CreditsPerWeek).HasColumnName("credits_per_week").HasColumnType("int").IsRequired(false);
        builder.HasIndex(new[] { "PackageId", "SlotType" }).HasDatabaseName("UQ_package_benefit_type").IsUnique();
        builder.HasOne<ServicePackage>().WithMany().HasForeignKey(x => x.PackageId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__service_p__packa__22FF2F51").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_package_benefit_type" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_order_amount", @"([amount_vnd]>=(0))");
            table.HasCheckConstraint("CK_order_status", @"([status]='REFUNDED' OR [status]='CANCELLED' OR [status]='PAID' OR [status]='PENDING_PAYMENT' OR [status]='DRAFT')");
        });
        builder.HasKey(x => x.Id).HasName("PK_orders");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.BuyerId).HasColumnName("buyer_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.PackageId).HasColumnName("package_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.AmountVnd).HasColumnName("amount_vnd").HasColumnType("bigint").IsRequired(true);
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('PENDING_PAYMENT')");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "BuyerId", "Status", "CreatedAt" }).HasDatabaseName("IX_orders_buyer_status").IsDescending(new[] { false, false, true });
        builder.HasOne<ServicePackage>().WithMany().HasForeignKey(x => x.PackageId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__orders__package___2AA05119").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_orders_buyer_status" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class PaymentTransactionConfiguration : IEntityTypeConfiguration<PaymentTransaction>
{
    public void Configure(EntityTypeBuilder<PaymentTransaction> builder)
    {
        builder.ToTable("payment_transactions", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_payment_amount", @"([amount_vnd]>=(0))");
            table.HasCheckConstraint("CK_payment_status", @"([status]='REFUNDED' OR [status]='FAILED' OR [status]='SUCCEEDED' OR [status]='PENDING')");
        });
        builder.HasKey(x => x.Id).HasName("PK_payment_transactions");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.OrderId).HasColumnName("order_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Provider).HasColumnName("provider").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.Provider).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Provider).HasDefaultValueSql(@"('SANDBOX')");
        builder.Property(x => x.ExternalTransactionId).HasColumnName("external_transaction_id").HasColumnType("varchar(128)").IsRequired(false);
        builder.Property(x => x.ExternalTransactionId).HasMaxLength(128).IsUnicode(false);
        builder.Property(x => x.IdempotencyKey).HasColumnName("idempotency_key").HasColumnType("varchar(128)").IsRequired(true);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128).IsUnicode(false);
        builder.Property(x => x.AmountVnd).HasColumnName("amount_vnd").HasColumnType("bigint").IsRequired(true);
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(20)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('PENDING')");
        builder.Property(x => x.AttemptedAt).HasColumnName("attempted_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.AttemptedAt).HasPrecision(3);
        builder.Property(x => x.AttemptedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.SettledAt).HasColumnName("settled_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.SettledAt).HasPrecision(3);
        builder.Property(x => x.FailureReason).HasColumnName("failure_reason").HasColumnType("nvarchar(255)").IsRequired(false);
        builder.Property(x => x.FailureReason).HasMaxLength(255).IsUnicode(true);
        builder.HasIndex(new[] { "OrderId", "AttemptedAt" }).HasDatabaseName("IX_payment_order_time").IsDescending(new[] { false, true });
        builder.HasIndex(new[] { "Provider", "ExternalTransactionId" }).HasDatabaseName("UX_payment_external_txn").IsUnique().HasFilter(@"([external_transaction_id] IS NOT NULL)");
        builder.HasIndex(new[] { "IdempotencyKey" }).HasDatabaseName("UQ_payment_idempotency").IsUnique();
        builder.HasIndex(new[] { "OrderId" }).HasDatabaseName("UX_payment_order_success").IsUnique().HasFilter(@"([status]='SUCCEEDED')");
        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__payment_t__order__3335971A").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_payment_order_time", "UQ_payment_idempotency", "UX_payment_external_txn", "UX_payment_order_success" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class SubscriptionConfiguration : IEntityTypeConfiguration<Subscription>
{
    public void Configure(EntityTypeBuilder<Subscription> builder)
    {
        builder.ToTable("subscriptions", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_subscription_dates", @"([starts_at] IS NULL OR [expires_at] IS NULL OR [expires_at]>[starts_at])");
            table.HasCheckConstraint("CK_subscription_active", @"([status]<>'ACTIVE' OR [student_id] IS NOT NULL AND [starts_at] IS NOT NULL AND [expires_at] IS NOT NULL)");
            table.HasCheckConstraint("CK_subscription_status", @"([status]='SUSPENDED' OR [status]='CANCELLED' OR [status]='EXPIRED' OR [status]='ACTIVE' OR [status]='AWAITING_ASSIGNMENT')");
        });
        builder.HasKey(x => x.Id).HasName("PK_subscriptions");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.StudentId).HasColumnName("student_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.OrderId).HasColumnName("order_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.ReplacesSubscriptionId).HasColumnName("replaces_subscription_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('AWAITING_ASSIGNMENT')");
        builder.Property(x => x.StartsAt).HasColumnName("starts_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.StartsAt).HasPrecision(3);
        builder.Property(x => x.ExpiresAt).HasColumnName("expires_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.ExpiresAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "OrderId" }).HasDatabaseName("UQ_subscription_order").IsUnique();
        builder.HasIndex(new[] { "StudentId", "Status" }).HasDatabaseName("IX_subscriptions_student_status").HasFilter(@"([student_id] IS NOT NULL)");
        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__subscript__order__3DB3258D").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Subscription>().WithMany().HasForeignKey(x => x.ReplacesSubscriptionId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__subscript__repla__3EA749C6").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_subscriptions_student_status", "UQ_subscription_order" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("invoices", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => x.Id).HasName("PK_invoices");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.OrderId).HasColumnName("order_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.InvoiceNumber).HasColumnName("invoice_number").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.InvoiceNumber).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.IssuedAt).HasColumnName("issued_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.IssuedAt).HasPrecision(3);
        builder.Property(x => x.IssuedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "InvoiceNumber" }).HasDatabaseName("UQ_invoice_number").IsUnique();
        builder.HasIndex(new[] { "OrderId" }).HasDatabaseName("UQ_invoice_order").IsUnique();
        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__invoices__order___4924D839").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_invoice_number", "UQ_invoice_order" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class PackageEntitlementConfiguration : IEntityTypeConfiguration<PackageEntitlement>
{
    public void Configure(EntityTypeBuilder<PackageEntitlement> builder)
    {
        builder.ToTable("package_entitlements", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_entitlement_period", @"([period_end]>=[period_start])");
            table.HasCheckConstraint("CK_entitlement_type", @"([allowed_slot_type]='ONLINE_ROOM' OR [allowed_slot_type]='HUB_SEAT' OR [allowed_slot_type]='SUPPORTER' OR [allowed_slot_type]='TEACHER_GROUP' OR [allowed_slot_type]='TEACHER_1_1')");
            table.HasCheckConstraint("CK_entitlement_nonnegative", @"([total_credits]>=(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_package_entitlements");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.SubscriptionId).HasColumnName("subscription_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.AllowedSlotType).HasColumnName("allowed_slot_type").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.AllowedSlotType).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.PeriodStart).HasColumnName("period_start").HasColumnType("date").IsRequired(true);
        builder.Property(x => x.PeriodEnd).HasColumnName("period_end").HasColumnType("date").IsRequired(true);
        builder.Property(x => x.TotalCredits).HasColumnName("total_credits").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.ExpiresAt).HasColumnName("expires_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.ExpiresAt).HasPrecision(3);
        builder.HasIndex(new[] { "SubscriptionId", "AllowedSlotType", "PeriodStart" }).HasDatabaseName("UQ_entitlement_period").IsUnique();
        builder.HasIndex(new[] { "SubscriptionId", "ExpiresAt" }).HasDatabaseName("IX_entitlements_subscription_expiry");
        builder.HasOne<Subscription>().WithMany().HasForeignKey(x => x.SubscriptionId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__package_e__subsc__4EDDB18F").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_entitlements_subscription_expiry", "UQ_entitlement_period" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable("rooms", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_room_capacity", @"([capacity]>(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_rooms");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Name).HasColumnName("name").HasColumnType("nvarchar(150)").IsRequired(true);
        builder.Property(x => x.Name).HasMaxLength(150).IsUnicode(true);
        builder.Property(x => x.Address).HasColumnName("address").HasColumnType("nvarchar(350)").IsRequired(false);
        builder.Property(x => x.Address).HasMaxLength(350).IsUnicode(true);
        builder.Property(x => x.Capacity).HasColumnName("capacity").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "Code" }).HasDatabaseName("UQ_room_code").IsUnique();
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_room_code" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class AvailabilityTemplateConfiguration : IEntityTypeConfiguration<AvailabilityTemplate>
{
    public void Configure(EntityTypeBuilder<AvailabilityTemplate> builder)
    {
        builder.ToTable("availability_templates", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_template_times", @"([end_time_local]>[start_time_local])");
            table.HasCheckConstraint("CK_template_resource", @"([slot_type]='HUB_SEAT' AND [room_id] IS NOT NULL OR [slot_type]<>'HUB_SEAT' AND [provider_id] IS NOT NULL)");
            table.HasCheckConstraint("CK_template_capacity", @"([capacity]>(0))");
            table.HasCheckConstraint("CK_template_day", @"([day_of_week]>=(0) AND [day_of_week]<=(6))");
            table.HasCheckConstraint("CK_template_type", @"([slot_type]='ONLINE_ROOM' OR [slot_type]='HUB_SEAT' OR [slot_type]='SUPPORTER' OR [slot_type]='TEACHER_GROUP' OR [slot_type]='TEACHER_1_1')");
        });
        builder.HasKey(x => x.Id).HasName("PK_availability_templates");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.ProviderId).HasColumnName("provider_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.RoomId).HasColumnName("room_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.DayOfWeek).HasColumnName("day_of_week").HasColumnType("tinyint").IsRequired(true);
        builder.Property(x => x.StartTimeLocal).HasColumnName("start_time_local").HasColumnType("time(0)").IsRequired(true);
        builder.Property(x => x.StartTimeLocal).HasPrecision(0);
        builder.Property(x => x.EndTimeLocal).HasColumnName("end_time_local").HasColumnType("time(0)").IsRequired(true);
        builder.Property(x => x.EndTimeLocal).HasPrecision(0);
        builder.Property(x => x.TimezoneId).HasColumnName("timezone_id").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.TimezoneId).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.TimezoneId).HasDefaultValueSql(@"('SE Asia Standard Time')");
        builder.Property(x => x.SlotType).HasColumnName("slot_type").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.SlotType).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.Capacity).HasColumnName("capacity").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.Capacity).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasOne<Room>().WithMany().HasForeignKey(x => x.RoomId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__availabil__room___5D2BD0E6").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) {  };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class SlotConfiguration : IEntityTypeConfiguration<Slot>
{
    public void Configure(EntityTypeBuilder<Slot> builder)
    {
        builder.ToTable("slots", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_slot_1to1_capacity", @"([slot_type]<>'TEACHER_1_1' OR [capacity]=(1))");
            table.HasCheckConstraint("CK_slot_resource", @"([slot_type]<>'HUB_SEAT' OR [room_id] IS NOT NULL)");
            table.HasCheckConstraint("CK_slot_time", @"([ends_at]>[starts_at])");
            table.HasCheckConstraint("CK_slot_capacity", @"([capacity]>(0))");
            table.HasCheckConstraint("CK_slot_type", @"([slot_type]='ONLINE_ROOM' OR [slot_type]='HUB_SEAT' OR [slot_type]='SUPPORTER' OR [slot_type]='TEACHER_GROUP' OR [slot_type]='TEACHER_1_1')");
            table.HasCheckConstraint("CK_slot_status", @"([status]='COMPLETED' OR [status]='CANCELLED' OR [status]='OPEN')");
        });
        builder.HasKey(x => x.Id).HasName("PK_slots");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.RoomId).HasColumnName("room_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.TemplateId).HasColumnName("template_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.SlotType).HasColumnName("slot_type").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.SlotType).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.StartsAt).HasColumnName("starts_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.StartsAt).HasPrecision(3);
        builder.Property(x => x.EndsAt).HasColumnName("ends_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.EndsAt).HasPrecision(3);
        builder.Property(x => x.Capacity).HasColumnName("capacity").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('OPEN')");
        builder.Property(x => x.MeetingUrl).HasColumnName("meeting_url").HasColumnType("nvarchar(1000)").IsRequired(false);
        builder.Property(x => x.MeetingUrl).HasMaxLength(1000).IsUnicode(true);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "RoomId", "StartsAt" }).HasDatabaseName("IX_slots_room_time").HasFilter(@"([room_id] IS NOT NULL)");
        builder.HasIndex(new[] { "StartsAt", "Status" }).HasDatabaseName("IX_slots_time_status");
        builder.HasOne<Room>().WithMany().HasForeignKey(x => x.RoomId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__slots__room_id__6991A7CB").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<AvailabilityTemplate>().WithMany().HasForeignKey(x => x.TemplateId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__slots__template___6A85CC04").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_slots_room_time", "IX_slots_time_status" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class SlotStaffAssignmentConfiguration : IEntityTypeConfiguration<SlotStaffAssignment>
{
    public void Configure(EntityTypeBuilder<SlotStaffAssignment> builder)
    {
        builder.ToTable("slot_staff_assignments", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_slot_staff_role", @"([staff_role]='TEACHER' OR [staff_role]='SUPPORTER')");
        });
        builder.HasKey(x => x.Id).HasName("PK_slot_staff_assignments");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.SlotId).HasColumnName("slot_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.StaffId).HasColumnName("staff_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.StaffRole).HasColumnName("staff_role").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.StaffRole).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.AssignedAt).HasColumnName("assigned_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.AssignedAt).HasPrecision(3);
        builder.Property(x => x.AssignedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "SlotId", "StaffId" }).HasDatabaseName("UQ_slot_staff").IsUnique();
        builder.HasOne<Slot>().WithMany().HasForeignKey(x => x.SlotId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__slot_staf__slot___76EBA2E9").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_slot_staff" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.ToTable("bookings", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_booking_rescheduled", @"([rescheduled_from_booking_id] IS NULL OR [rescheduled_from_booking_id]<>[id])");
            table.HasCheckConstraint("CK_booking_status", @"([status]='RESCHEDULED' OR [status]='NO_SHOW' OR [status]='CANCELLED_BY_PROVIDER' OR [status]='CANCELLED_BY_STUDENT' OR [status]='COMPLETED' OR [status]='CONFIRMED')");
        });
        builder.HasKey(x => x.Id).HasName("PK_bookings");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.StudentId).HasColumnName("student_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.SlotId).HasColumnName("slot_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.EntitlementId).HasColumnName("entitlement_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.RescheduledFromBookingId).HasColumnName("rescheduled_from_booking_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(32)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(32).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('CONFIRMED')");
        builder.Property(x => x.CancellationReason).HasColumnName("cancellation_reason").HasColumnType("nvarchar(500)").IsRequired(false);
        builder.Property(x => x.CancellationReason).HasMaxLength(500).IsUnicode(true);
        builder.Property(x => x.CancelledAt).HasColumnName("cancelled_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.CancelledAt).HasPrecision(3);
        builder.Property(x => x.BookedAt).HasColumnName("booked_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.BookedAt).HasPrecision(3);
        builder.Property(x => x.BookedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.UpdatedAt).HasPrecision(3);
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "StudentId", "BookedAt" }).HasDatabaseName("IX_bookings_student_time").IsDescending(new[] { false, true });
        builder.HasIndex(new[] { "SlotId", "Status" }).HasDatabaseName("IX_bookings_slot_status");
        builder.HasIndex(new[] { "StudentId", "SlotId" }).HasDatabaseName("UX_booking_confirmed_student_slot").IsUnique().HasFilter(@"([status]='CONFIRMED')");
        builder.HasOne<PackageEntitlement>().WithMany().HasForeignKey(x => x.EntitlementId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__bookings__entitl__7F80E8EA").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Booking>().WithMany().HasForeignKey(x => x.RescheduledFromBookingId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__bookings__resche__00750D23").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Slot>().WithMany().HasForeignKey(x => x.SlotId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__bookings__slot_i__7E8CC4B1").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_bookings_slot_status", "IX_bookings_student_time", "UX_booking_confirmed_student_slot" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class QuotaLedgerConfiguration : IEntityTypeConfiguration<QuotaLedger>
{
    public void Configure(EntityTypeBuilder<QuotaLedger> builder)
    {
        builder.ToTable("quota_ledgers", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_quota_deltas", @"([entry_type]='CREDIT' AND [available_delta]>(0) AND [reserved_delta]=(0) AND [booking_id] IS NULL OR [entry_type]='LOCK' AND [available_delta]<(0) AND [reserved_delta]=( -[available_delta]) AND [booking_id] IS NOT NULL OR ([entry_type]='FORFEIT' OR [entry");
            table.HasCheckConstraint("CK_quota_entry", @"([entry_type]='CONVERT' OR [entry_type]='EXPIRE' OR [entry_type]='REFUND' OR [entry_type]='FORFEIT' OR [entry_type]='CONSUME' OR [entry_type]='LOCK' OR [entry_type]='CREDIT')");
        });
        builder.HasKey(x => x.Id).HasName("PK_quota_ledgers");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.EntitlementId).HasColumnName("entitlement_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.BookingId).HasColumnName("booking_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.EntryType).HasColumnName("entry_type").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.EntryType).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.AvailableDelta).HasColumnName("available_delta").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.ReservedDelta).HasColumnName("reserved_delta").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.Reason).HasColumnName("reason").HasColumnType("nvarchar(255)").IsRequired(true);
        builder.Property(x => x.Reason).HasMaxLength(255).IsUnicode(true);
        builder.Property(x => x.Reason).HasDefaultValueSql(@"(N'')");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "BookingId" }, "UX_quota_one_lock").IsUnique().HasFilter(@"([entry_type]='LOCK')");
        builder.HasIndex(new[] { "BookingId" }, "UX_quota_one_terminal").IsUnique().HasFilter(@"([entry_type] IN ('CONSUME', 'FORFEIT', 'REFUND'))");
        builder.HasIndex(new[] { "EntitlementId", "CreatedAt" }).HasDatabaseName("IX_quota_ledgers_entitlement_time").IsDescending(new[] { false, true });
        builder.HasOne<Booking>().WithMany().HasForeignKey(x => x.BookingId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__quota_led__booki__09FE775D").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<PackageEntitlement>().WithMany().HasForeignKey(x => x.EntitlementId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__quota_led__entit__090A5324").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_quota_ledgers_entitlement_time", "UX_quota_one_lock", "UX_quota_one_terminal" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class AttendanceRecordConfiguration : IEntityTypeConfiguration<AttendanceRecord>
{
    public void Configure(EntityTypeBuilder<AttendanceRecord> builder)
    {
        builder.ToTable("attendance_records", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_attendance_times", @"([checked_out_at] IS NULL OR [checked_in_at] IS NOT NULL AND [checked_out_at]>=[checked_in_at])");
            table.HasCheckConstraint("CK_attendance_noshow", @"([attendance_status]<>'NO_SHOW' OR [checked_in_at] IS NULL)");
            table.HasCheckConstraint("CK_attendance_status", @"([attendance_status]='NO_SHOW' OR [attendance_status]='LATE' OR [attendance_status]='PRESENT')");
        });
        builder.HasKey(x => x.Id).HasName("PK_attendance");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.BookingId).HasColumnName("booking_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.RecordedBy).HasColumnName("recorded_by").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.AttendanceStatus).HasColumnName("attendance_status").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.AttendanceStatus).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.CheckedInAt).HasColumnName("checked_in_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.CheckedInAt).HasPrecision(3);
        builder.Property(x => x.CheckedOutAt).HasColumnName("checked_out_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.CheckedOutAt).HasPrecision(3);
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnType("nvarchar(500)").IsRequired(false);
        builder.Property(x => x.Notes).HasMaxLength(500).IsUnicode(true);
        builder.Property(x => x.RecordedAt).HasColumnName("recorded_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.RecordedAt).HasPrecision(3);
        builder.Property(x => x.RecordedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "BookingId" }).HasDatabaseName("UQ_attendance_booking").IsUnique();
        builder.HasOne<Booking>().WithMany().HasForeignKey(x => x.BookingId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__attendanc__booki__1387E197").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_attendance_booking" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}
