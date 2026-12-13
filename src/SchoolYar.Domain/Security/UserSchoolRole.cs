using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Security;

/// <summary>
/// تخصیص نقش به کاربر در یک مدرسه مشخص (چندنقشی و چندمدرسه‌ای).
/// </summary>
public class UserSchoolRole : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid UserId { get; set; }
    /// <summary>نام نقش (یکی از <see cref="AppRoles.All"/>).</summary>
    public string Role { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}