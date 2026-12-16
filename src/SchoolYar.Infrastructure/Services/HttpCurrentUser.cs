using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using SchoolYar.Domain.Common;

namespace SchoolYar.Infrastructure.Services;

/// <summary>پیاده‌سازی ICurrentUser از روی هویت درخواست HTTP جاری.</summary>
public class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    // خواندن پرنسیپال در هر دسترسی: capture در سازنده ممکن است هویت null/قدیمی باشد
    // اگر سرویس پیش از میدل‌ور authenticate ساخته شود (ریشهٔ باگ 2601 پیام‌ها).
    private ClaimsPrincipal? _principal => httpContextAccessor.HttpContext?.User;

    public Guid? UserId
    {
        get
        {
            var value = _principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public string? UserName => _principal?.Identity?.Name;
    public string? FullName => _principal?.FindFirst("full_name")?.Value;
    public string? ActiveRole => _principal?.FindFirst("active_role")?.Value;

    public Guid? SchoolId
    {
        get
        {
            var value = _principal?.FindFirst("school_id")?.Value;
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public bool IsPlatformAdmin =>
        _principal?.IsInRole(SchoolYar.Domain.Security.AppRoles.PlatformAdmin) == true;

    public bool IsAuthenticated => _principal?.Identity?.IsAuthenticated == true;
}