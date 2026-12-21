using Microsoft.EntityFrameworkCore;
using TPAI.Module.PlatformWorkspaces.Domain;
using TPAI.Module.PlatformWorkspaces.Infrastructure;
using TPAI.SharedKernel.Security;

namespace TPAI.Module.PlatformWorkspaces.Features;

public sealed record AcademicPrincipal(Guid UserId, string Email, string FullName, IReadOnlyList<string> Roles)
{
    public bool IsAcademicManager =>
        Roles.Contains("ACADEMIC_MANAGER", StringComparer.OrdinalIgnoreCase) ||
        Roles.Contains("PLATFORM_ADMIN", StringComparer.OrdinalIgnoreCase);

    public bool IsStudent =>
        Roles.Contains("STUDENT", StringComparer.OrdinalIgnoreCase);
}

/// <summary>Identity/RBAC/audit operations for the Academic Manager slice, backed by users/roles/user_roles/audit_logs.</summary>
public sealed class AcademicAuthService(PlatformWorkspacesDbContext db, SignedTokenService tokens)
{
    public async Task<AcademicPrincipal?> AuthenticateAsync(string email, string password, CancellationToken ct)
    {
        var normalized = email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == normalized, ct);
        if (user is null || user.AccountStatus != "ACTIVE") return null;
        if (!PasswordHasher.Verify(password, user.PasswordHash)) return null;
        var roles = await GetRoleCodesAsync(user.Id, ct);
        return new AcademicPrincipal(user.Id, user.Email ?? normalized, user.FullName, roles);
    }

    public async Task<IReadOnlyList<string>> GetRoleCodesAsync(Guid userId, CancellationToken ct)
    {
        var roleIds = await db.UserRoles.AsNoTracking().Where(ur => ur.UserId == userId).Select(ur => ur.RoleId).ToListAsync(ct);
        return await db.Roles.AsNoTracking().Where(r => roleIds.Contains(r.Id) && r.IsActive).Select(r => r.Code).ToListAsync(ct);
    }

    public async Task<AcademicPrincipal?> GetPrincipalAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.AccountStatus != "ACTIVE") return null;
        var roleIds = await db.UserRoles.AsNoTracking().Where(ur => ur.UserId == userId).Select(ur => ur.RoleId).ToListAsync(ct);
        var roles = await db.Roles.AsNoTracking().Where(r => roleIds.Contains(r.Id) && r.IsActive).Select(r => r.Code).ToListAsync(ct);
        return new AcademicPrincipal(user.Id, user.Email ?? user.Username ?? "", user.FullName, roles);
    }

    public (string Token, DateTimeOffset ExpiresAt) IssueToken(AcademicPrincipal principal, TimeSpan lifetime) =>
        tokens.Issue(principal.UserId, principal.Email, principal.Roles, lifetime);

    public async Task AuditAsync(Guid? actorId, string action, string entityType, Guid? entityId, string metadataJson, CancellationToken ct)
    {
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(), ActorId = actorId, Action = action, EntityType = entityType,
            EntityId = entityId, MetadataJson = metadataJson, CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Idempotently creates (or repairs role assignment for) the local Academic Manager from secure local config. Password is never stored in source.</summary>
    public async Task<bool> EnsureBootstrapManagerAsync(string email, string password, string fullName, CancellationToken ct)
    {
        var normalized = email.Trim().ToLowerInvariant();
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Code == "ACADEMIC_MANAGER", ct)
            ?? throw new InvalidOperationException("Role ACADEMIC_MANAGER không tồn tại trong bảng roles; không tự tạo role ngoài phạm vi.");
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == normalized, ct);
        if (user is null)
        {
            user = new User
            {
                Id = Guid.NewGuid(), Email = normalized, Username = null,
                PasswordHash = PasswordHasher.Hash(password), FullName = fullName,
                AccountStatus = "ACTIVE", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
            };
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
        }
        var assigned = await db.UserRoles.AnyAsync(ur => ur.UserId == user.Id && ur.RoleId == role.Id, ct);
        if (!assigned)
        {
            db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id, AssignedBy = null, AssignedAt = DateTime.UtcNow });
            await db.SaveChangesAsync(ct);
        }
        return true;
    }
}
