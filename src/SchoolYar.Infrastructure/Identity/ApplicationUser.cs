using Microsoft.AspNetCore.Identity;

namespace SchoolYar.Infrastructure.Identity;

/// <summary>کاربر سامانه با کلید Guid.</summary>
public class ApplicationUser : IdentityUser<Guid>
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string FullName => $"{FirstName} {LastName}".Trim();
    public string? NationalId { get; set; }
    public string? ProfilePhotoPath { get; set; }
    public bool IsActiveAccount { get; set; } = true;
    /// <summary>نقش فعال کاربر (برای کاربران چندنقش)؛ برای نقش فعال منو/داشبورد اعمال می‌شود.</summary>
    public string? ActiveRole { get; set; }
    /// <summary>تم روشن/تاریک ذخیره‌شده (null = ترجیح سیستم).</summary>
    public string? ThemePreference { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}