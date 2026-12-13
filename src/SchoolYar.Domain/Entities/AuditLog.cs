namespace SchoolYar.Domain.Entities;

public enum AuditAction
{
    Create = 0,
    Update = 1,
    StatusChange = 2,
    SoftDelete = 3,
    HardDelete = 4,
    Login = 5,
    Logout = 6,
    PasswordChange = 7,
    RoleChange = 8,
    PermissionChange = 9,
    EmergencyAccess = 10,
}

/// <summary>یک تغییر فیلد در ویرایش.</summary>
public record AuditFieldChange(string FieldName, string? OldValue, string? NewValue);

/// <summary>
/// سوابق ممیزی تغییرات؛ فقط افزودنی است و ویرایش/حذف نمی‌شود (بند 13.09).
/// </summary>
public class AuditLog
{
    public long Id { get; set; }
    public Guid? SchoolId { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public AuditAction Action { get; set; }
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }
    public string? ActiveRole { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTime OccurredAt { get; set; }
    /// <summary>تغییرات فیلدها به‌صورت JSON ساختاریافته.</summary>
    public string? ChangesJson { get; set; }
    public string? SummaryFa { get; set; }
}