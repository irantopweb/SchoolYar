using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Web.Services;

/// <summary>نتیجهٔ محاسبهٔ زنگ جاری/بعدی برای یک روز (OR-06 TASK 03/04).</summary>
public sealed record BellNowInfo(int? CurrentPeriod, int? NextPeriod, bool HasSchedule, TimeSpan LocalNow);

/// <summary>
/// منبع یگانهٔ ساعت‌بندی روز آموزشی برای همهٔ کنترلرها (OR-06 TASK 03/04):
/// هیچ‌جا عدد ثابت ۷ صبح یا ۹۰ دقیقه‌ای نباید هاردکد شود.
/// </summary>
public interface IBellScheduleService
{
    /// <summary>ردیف‌های مؤثر ساعت‌بندی برای یک روز (زنگ‌های درس + استراحت‌ها) به ترتیب زمانی.</summary>
    Task<List<SchoolBellPeriod>> GetDayPatternAsync(Guid? schoolId, Guid? yearId, int dayOfWeek, CancellationToken ct = default);

    /// <summary>زنگ جاری و زنگ بعدی بر اساس ساعت واقعی و الگوی ساعت‌بندی مدرسه.</summary>
    Task<BellNowInfo> GetNowAsync(Guid? schoolId, Guid? yearId, int dayOfWeek, CancellationToken ct = default);
}

public sealed class BellScheduleService(SchoolYarDbContext db) : IBellScheduleService
{
    public async Task<List<SchoolBellPeriod>> GetDayPatternAsync(Guid? schoolId, Guid? yearId, int dayOfWeek, CancellationToken ct = default)
    {
        var q = db.SchoolBellPeriods.IgnoreQueryFilters().AsNoTracking()
            .Where(p => !p.IsDeleted && p.IsActive);
        if (schoolId is Guid sid) q = q.Where(p => p.SchoolId == sid);
        var all = await q.ToListAsync(ct);
        return BellScheduleResolver.ResolveDay(all, yearId, dayOfWeek);
    }

    public async Task<BellNowInfo> GetNowAsync(Guid? schoolId, Guid? yearId, int dayOfWeek, CancellationToken ct = default)
    {
        var rows = await GetDayPatternAsync(schoolId, yearId, dayOfWeek, ct);
        var localNow = PersianDateHelper.UtcToLocal(DateTime.UtcNow);
        var t = localNow.TimeOfDay;
        return new BellNowInfo(
            BellScheduleResolver.CurrentLessonPeriod(rows, t),
            BellScheduleResolver.NextLessonPeriod(rows, t),
            rows.Count > 0,
            t);
    }
}
