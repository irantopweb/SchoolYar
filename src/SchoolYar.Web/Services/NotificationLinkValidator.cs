using Microsoft.EntityFrameworkCore;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Web.Services;

/// <summary>
/// OR-07.2.4 TASK 02: اعتبارسنجی «لینک اعلان/پیام» پیش از نمایش به کاربر.
/// اعلان تاریخی حفظ می‌شود، اما اگر منبع آن (تکلیف/درس/پذیرش/…) حذف شده یا دیگر در دسترس نیست،
/// لینک شکسته نمایش داده نمی‌شود و پیام فارسی صریح «منبع این اعلان اکنون در دسترس نیست» داده می‌شود.
/// فقط مسیرهای شناخته‌شده بررسی می‌شوند؛ لینک‌های ناشناخته معتبر فرض می‌شوند (بدون حذف اعلان).
/// </summary>
public static class NotificationLinkValidator
{
    /// <summary>نتیجهٔ بررسی لینک: لینک سالم (یا null اگر باید نمایش داده نشود) + پرچم نامعتبری.</summary>
    public sealed record Result(string? SafeLinkUrl, bool IsInvalid);

    public static async Task<Result> ValidateAsync(SchoolYarDbContext db, string? linkUrl, Guid? schoolId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(linkUrl)) return new(linkUrl, false);
        var url = linkUrl.Trim();
        // فقط مسیرهای داخلی؛ هر چیز دیگر بدون تغییر
        var path = url.Split('?')[0].TrimEnd('/');
        var segs = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segs.Length < 3) return new(url, false);

        // /StudentPortal/Homework/{guid} → منبع تکلیف باید موجود و منتشر/بسته باشد (حذف‌شده نباشد)
        if (segs[0].Equals("StudentPortal", StringComparison.OrdinalIgnoreCase)
            && segs[1].Equals("Homework", StringComparison.OrdinalIgnoreCase))
        {
            if (!Guid.TryParse(segs[2], out var hwId)) return new(url, false);
            var ok = await db.Homeworks.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(h => h.Id == hwId && !h.IsDeleted
                               && (h.Status == Domain.Entities.HomeworkStatus.Published || h.Status == Domain.Entities.HomeworkStatus.Closed)
                               && (schoolId == null || h.SchoolId == schoolId), ct);
            return ok ? new(url, false) : new(null, true);
        }

        // /StudentPortal/Subject/{guid} → درس باید موجود باشد
        if (segs[0].Equals("StudentPortal", StringComparison.OrdinalIgnoreCase)
            && segs[1].Equals("Subject", StringComparison.OrdinalIgnoreCase))
        {
            if (!Guid.TryParse(segs[2], out var subId)) return new(url, false);
            var ok = await db.Subjects.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(s => s.Id == subId && !s.IsDeleted && (schoolId == null || s.SchoolId == schoolId), ct);
            return ok ? new(url, false) : new(null, true);
        }

        // /Admissions/.../{guid} → درخواست پذیرش باید موجود باشد
        if (segs[0].Equals("Admissions", StringComparison.OrdinalIgnoreCase) && segs.Length >= 3)
        {
            if (!Guid.TryParse(segs[^1], out var admId)) return new(url, false);
            var ok = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(a => a.Id == admId && !a.IsDeleted && (schoolId == null || a.SchoolId == schoolId), ct);
            return ok ? new(url, false) : new(null, true);
        }

        // سایر مسیرها: معتبر تلقی شود (سیاست عدم حذف/اثبات‌نشده)
        return new(url, false);
    }

    public const string InvalidLinkMessageFa = "منبع این اعلان دیگر در دسترس نیست (حذف یا آرشیو شده است).";
}
