using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Identity;

namespace SchoolYar.Infrastructure.Services;

public interface IPermissionEvaluator
{
    Task<HashSet<string>> GetEffectivePermissionsAsync(Guid userId, string? role);
    Task<bool> HasPermissionAsync(Guid userId, string permission, string? role = null);
}

/// <summary>
/// ارزیابی مجوزها از جدول RolePermissions بر اساس نقش فعال کاربر.
/// </summary>
public class PermissionEvaluator(SchoolYarDbContext db) : IPermissionEvaluator
{
    public async Task<HashSet<string>> GetEffectivePermissionsAsync(Guid userId, string? role)
    {
        var effectiveRole = role ?? (await db.Users
            .Where(u => u.Id == userId)
            .Select(u => u.ActiveRole)
            .FirstOrDefaultAsync());

        if (string.IsNullOrEmpty(effectiveRole))
            return [];

        if (effectiveRole == AppRoles.PlatformAdmin)
            return ["*"];

        var perms = await db.RolePermissions
            .Where(rp => rp.Role == effectiveRole)
            .Select(rp => rp.Permission)
            .ToListAsync();
        return perms.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public async Task<bool> HasPermissionAsync(Guid userId, string permission, string? role = null)
    {
        var perms = await GetEffectivePermissionsAsync(userId, role);
        return perms.Contains("*") || perms.Contains(permission);
    }
}