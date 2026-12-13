using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolYar.Domain.Common;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Infrastructure.Services;

public interface IAuditService
{
    Task LogAsync(string entityType, string entityId, AuditAction action,
        IEnumerable<AuditFieldChange>? changes = null, string? summaryFa = null, Guid? schoolId = null);
    Task LogStatusChangeAsync(string entityType, string entityId, string fromFa, string toFa,
        Guid? schoolId = null, string? summaryFa = null);
}

/// <summary>
/// ثبت سوابق ممیزی ساختاریافته. فیلدهای حساس (رمز/توکن) هرگز در Before/After ذخیره نمی‌شوند (بند 13.10).
/// </summary>
public class AuditService(SchoolYarDbContext db, ICurrentUser currentUser) : IAuditService
{
    private static readonly HashSet<string> SensitiveFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Password", "PasswordHash", "SecurityStamp", "RowVersion", "TwoFactorToken", "ResetCode",
    };

    public async Task LogAsync(string entityType, string entityId, AuditAction action,
        IEnumerable<AuditFieldChange>? changes = null, string? summaryFa = null, Guid? schoolId = null)
    {
        var safeChanges = changes?
            .Where(c => !SensitiveFields.Contains(c.FieldName))
            .Select(c => c.OldValue is null && c.NewValue is null ? c with { OldValue = null, NewValue = "تغییر کرد" } : c)
            .ToList();

        db.AuditLogs.Add(new AuditLog
        {
            SchoolId = schoolId ?? currentUser.SchoolId,
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            UserId = currentUser.UserId,
            UserName = currentUser.FullName ?? currentUser.UserName,
            ActiveRole = currentUser.ActiveRole,
            CorrelationId = Activity.Current?.Id ?? Guid.NewGuid().ToString("N")[..16],
            OccurredAt = DateTime.UtcNow,
            ChangesJson = safeChanges is null ? null : JsonSerializer.Serialize(safeChanges),
            SummaryFa = summaryFa,
        });
        await db.SaveChangesAsync();
    }

    public Task LogStatusChangeAsync(string entityType, string entityId, string fromFa, string toFa,
        Guid? schoolId = null, string? summaryFa = null)
        => LogAsync(entityType, entityId, AuditAction.StatusChange,
            [new AuditFieldChange("وضعیت", fromFa, toFa)],
            summaryFa ?? $"وضعیت از «{fromFa}» به «{toFa}» تغییر کرد.", schoolId);

    /// <summary>مقایسه دو شیء برای یافتن تغییرات فیلدهای ساده (برای فرم‌های ویرایش).</summary>
    public static List<AuditFieldChange> Diff(object oldEntity, object newEntity)
    {
        var changes = new List<AuditFieldChange>();
        foreach (var prop in oldEntity.GetType().GetProperties())
        {
            if (prop.Name is nameof(AuditableEntity.Id) or "RowVersion" or nameof(AuditableEntity.CreatedAt)
                or nameof(AuditableEntity.CreatedBy) or nameof(AuditableEntity.UpdatedAt) or nameof(AuditableEntity.UpdatedBy)
                or nameof(AuditableEntity.IsDeleted) or nameof(AuditableEntity.DeletedAt) or nameof(AuditableEntity.DeletedBy))
                continue;
            if (prop.GetIndexParameters().Length > 0) continue;
            var oldVal = Convert.ToString(prop.GetValue(oldEntity));
            var newVal = Convert.ToString(prop.GetValue(newEntity));
            if (!string.Equals(oldVal, newVal, StringComparison.Ordinal))
                changes.Add(new AuditFieldChange(prop.Name, Truncate(oldVal), Truncate(newVal)));
        }
        return changes;
    }

    private static string? Truncate(string? value) =>
        value is null ? null : value.Length > 200 ? value[..200] + "…" : value;
}