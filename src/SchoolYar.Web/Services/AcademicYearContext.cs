using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Web.Services;

/// <summary>
/// منبع مشترک «سال تحصیلی نمایشی» کاربر (Phase 7.1 §0-3).
/// سال نمایشی = کوکی انتخاب کاربر (در صورت تأیید relative به مدرسه) وگرنه سال جاری مدرسه.
/// همهٔ صفحات (سربرگ، پرونده، کارنامه، پذیرش، …) از همین‌جا تغذیه می‌شوند تا «سال انتخاب‌شده»
/// همه‌جا یکسان باشد و سال فعال مدرسه (IsCurrent) هرگز تغییر نکند.
/// </summary>
public static class AcademicYearContext
{
    public const string CookieName = "sy-display-year";

    /// <summary>سال تحصیلی جاری مدرسه (IsCurrent) — منبع یگانهٔ مرکزی برای «عملیات جاری».</summary>
    public static async Task<Guid?> ResolveCurrentYearAsync(Guid schoolId, SchoolYarDbContext db, CancellationToken ct = default)
    {
        return await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
            .Where(y => y.SchoolId == schoolId && y.IsCurrent && !y.IsDeleted)
            .Select(y => (Guid?)y.Id).FirstOrDefaultAsync(ct);
    }

    /// <summary>سال نمایشی معتبر را برمی‌گرداند: کوکی کاربر (validated) در اولویت، وگرنه سال جاری مدرسه.</summary>
    public static async Task<Guid?> ResolveDisplayYearAsync(
        IRequestCookieCollection? cookies, Guid schoolId, SchoolYarDbContext db, CancellationToken ct = default)
    {
        var currentYearId = await ResolveCurrentYearAsync(schoolId, db, ct);

        if (cookies is not null && cookies.TryGetValue(CookieName, out var raw) && Guid.TryParse(raw, out var cookieYear))
        {
            var belongs = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(y => y.Id == cookieYear && y.SchoolId == schoolId && !y.IsDeleted, ct);
            if (belongs) return cookieYear;
        }
        return currentYearId;
    }
}