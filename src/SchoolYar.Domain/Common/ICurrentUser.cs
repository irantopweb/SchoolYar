namespace SchoolYar.Domain.Common;

/// <summary>
/// بازنمایی کاربر جاری درخواست؛ توسط لایه زیرساخت پیاده‌سازی می‌شود.
/// </summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    string? UserName { get; }
    string? FullName { get; }
    string? ActiveRole { get; }
    /// <summary>شناسه مدرسه فعال؛ برای مدیرکل پلتفرم null است.</summary>
    Guid? SchoolId { get; }
    bool IsPlatformAdmin { get; }
    bool IsAuthenticated { get; }
}