using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Web.Services;

/// <summary>نتیجهٔ محاسبهٔ زنگ جاری/بعدی برای یک روز (OR-06 TASK 03/04).</summary>
public sealed record BellNowInfo(int? CurrentPeriod, int? NextPeriod, bool HasSchedule, TimeSpan LocalNow,
    bool IsHoliday = false, string? OverrideTitleFa = null);

/// <summary>
/// منبع یگانهٔ ساعت‌بندی روز آموزشی برای همهٔ کنترلرها (OR-06 TASK 03/04):
/// هیچ‌جا عدد ثابت ۷ صبح یا ۹۰ دقیقه‌ای نباید هاردکد شود.
/// </summary>
public interface IBellScheduleService
{
    /// <summary>الگوی مؤثر یک تاریخ (استثنای تاریخ‌محور یا الگوی عادی مدرسه).</summary>
    Task<BellDayPattern> GetDayPatternAsync(Guid? schoolId, Guid? yearId, int dayOfWeek, DateTime? date = null, CancellationToken ct = default);

    /// <summary>زنگ جاری و زنگ بعدی بر اساس ساعت واقعی و الگوی ساعت‌بندی مدرسه.</summary>
    Task<BellNowInfo> GetNowAsync(Guid? schoolId, Guid? yearId, int dayOfWeek, DateTime? date = null, CancellationToken ct = default);
}

public sealed class BellScheduleService(SchoolYarDbContext db) : IBellScheduleService
{
    public async Task<BellDayPattern> GetDayPatternAsync(Guid? schoolId, Guid? yearId, int dayOfWeek, DateTime? date = null, CancellationToken ct = default)
    {
        var q = db.SchoolBellPeriods.IgnoreQueryFilters().AsNoTracking()
            .Where(p => !p.IsDeleted && p.IsActive);
        if (schoolId is Guid sid) q = q.Where(p => p.SchoolId == sid);
        var all = await q.ToListAsync(ct);

        var oq = db.SchoolBellScheduleOverrides.IgnoreQueryFilters().AsNoTracking()
            .Where(o => !o.IsDeleted && o.IsActive);
        if (schoolId is Guid sid2) oq = oq.Where(o => o.SchoolId == sid2);
        var overrides = await oq.ToListAsync(ct);

        var day = date ?? PersianDateHelper.TodayInTimeZone();
        return BellScheduleResolver.ResolveForDate(all, overrides, yearId, dayOfWeek, day);
    }

    public async Task<BellNowInfo> GetNowAsync(Guid? schoolId, Guid? yearId, int dayOfWeek, DateTime? date = null, CancellationToken ct = default)
    {
        var pattern = await GetDayPatternAsync(schoolId, yearId, dayOfWeek, date, ct);
        var rows = pattern.Rows;
        var localNow = PersianDateHelper.UtcToLocal(DateTime.UtcNow);
        var t = localNow.TimeOfDay;
        return new BellNowInfo(
            BellScheduleResolver.CurrentLessonPeriod(rows, t),
            BellScheduleResolver.NextLessonPeriod(rows, t),
            rows.Count > 0,
            t,
            pattern.IsHoliday,
            pattern.Override?.Title);
    }
}
