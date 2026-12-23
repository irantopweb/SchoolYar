using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>نوع ردیف ساعت‌بندی روز آموزشی (OR-06 TASK 03).</summary>
public enum BellPeriodKind
{
    /// <summary>زنگ درس</summary>
    Lesson = 0,
    /// <summary>زنگ تفریح</summary>
    Break = 1,
    /// <summary>زمان ناهار</summary>
    Lunch = 2,
    /// <summary>زمان نماز</summary>
    Prayer = 3,
}

/// <summary>
/// یک ردیف ساعت‌بندی مدرسه (زنگ درس یا استراحت/ناهار/نماز).
/// دامنه: مدرسه + (اختیاری) سال تحصیلی + (اختیاری) روز هفته تا «برنامه متفاوت روزهای هفته» ممکن باشد.
/// </summary>
public class SchoolBellPeriod : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }

    /// <summary>اگر null باشد، الگوی پیش‌فرض همهٔ سال‌ها (سطح مدرسه).</summary>
    public Guid? AcademicYearId { get; set; }

    /// <summary>0=شنبه … 6=جمعه؛ null = همهٔ روزها (الگوی پیش‌فرض).</summary>
    public int? DayOfWeek { get; set; }

    /// <summary>ترتیب نمایش (صعودی).</summary>
    public int OrderIndex { get; set; }

    /// <summary>شمارهٔ زنگ درسی ۱..N برای Kind=Lesson؛ برای استراحت null.</summary>
    public int? PeriodIndex { get; set; }

    public BellPeriodKind Kind { get; set; } = BellPeriodKind.Lesson;

    /// <summary>عنوان نمایشی (مثلاً «زنگ اول»، «تفریح»، «نماز»).</summary>
    public string Title { get; set; } = string.Empty;

    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>برچسب‌های فارسی ساعت‌بندی (بدون نمایش Enum خام در رابط کاربری).</summary>
public static class BellPeriodKindFa
{
    public static string ToFa(BellPeriodKind kind) => kind switch
    {
        BellPeriodKind.Break => "زنگ تفریح",
        BellPeriodKind.Lunch => "ناهار",
        BellPeriodKind.Prayer => "نماز",
        _ => "زنگ درس",
    };

    public static string DayFa(int? dayOfWeek) => dayOfWeek switch
    {
        null => "همهٔ روزها",
        0 => "شنبه",
        1 => "یکشنبه",
        2 => "دوشنبه",
        3 => "سه‌شنبه",
        4 => "چهارشنبه",
        5 => "پنجشنبه",
        6 => "جمعه",
        _ => "—",
    };
}

/// <summary>
/// قواعد خالص ساعت‌بندی (بدون وابستگی به EF) — قابل آزمون واحد.
/// </summary>
public static class BellScheduleRules
{
    public const int MinDurationMinutes = 5;
    public const int MaxDurationMinutes = 240;

    /// <summary>ردیف سادهٔ قابل اعتبارسنجی (مستقل از موجودیت EF).</summary>
    public sealed record Row(int OrderIndex, int? PeriodIndex, BellPeriodKind Kind,
        TimeSpan Start, TimeSpan End, string Title);

    /// <summary>
    /// اعتبارسنجی مجموعهٔ یک روز: بازهٔ معتبر، عدم تداخل، ترتیب صعودی، شماره‌گذاری پیوستهٔ زنگ‌های درس.
    /// خروجی: فهرست پیام‌های فارسی خطا (خالی = معتبر).
    /// </summary>
    public static List<string> Validate(IEnumerable<Row> rows)
    {
        var errors = new List<string>();
        var list = rows.OrderBy(r => r.OrderIndex).ToList();
        if (list.Count == 0)
        {
            errors.Add("دست‌کم یک زنگ درسی باید تعریف شود.");
            return errors;
        }

        foreach (var r in list)
        {
            var duration = (r.End - r.Start).TotalMinutes;
            if (r.Start < TimeSpan.Zero || r.End > TimeSpan.FromHours(24))
                errors.Add($"ردیف «{Label(r)}»: ساعت خارج از محدودهٔ شبانه‌روز است.");
            else if (duration <= 0)
                errors.Add($"ردیف «{Label(r)}»: ساعت پایان باید بعد از ساعت شروع باشد.");
            else if (duration < MinDurationMinutes)
                errors.Add($"ردیف «{Label(r)}»: مدت باید حداقل {MinDurationMinutes} دقیقه باشد.");
            else if (duration > MaxDurationMinutes)
                errors.Add($"ردیف «{Label(r)}»: مدت نمی‌تواند بیش از {MaxDurationMinutes} دقیقه باشد.");

            if (string.IsNullOrWhiteSpace(r.Title))
                errors.Add($"ردیف {r.OrderIndex}: عنوان نمی‌تواند خالی باشد.");
        }

        // عدم تداخل بر اساس ترتیب زمانی (پایان زنگ قبلی می‌تواند مساوی شروع بعدی باشد)
        var byTime = list.OrderBy(r => r.Start).ThenBy(r => r.End).ToList();
        for (int i = 1; i < byTime.Count; i++)
        {
            var prev = byTime[i - 1];
            var cur = byTime[i];
            if (cur.Start < prev.End)
                errors.Add($"ردیف‌های «{Label(prev)}» و «{Label(cur)}» هم‌پوشانی زمانی دارند (پایان باید مساوی یا قبل از شروع بعدی باشد).");
        }

        // زنگ‌های درسی: شمارهٔ پیوسته ۱..N به ترتیب زمانی
        var lessons = list.Where(r => r.Kind == BellPeriodKind.Lesson).OrderBy(r => r.Start).ToList();
        if (lessons.Count == 0)
        {
            errors.Add("دست‌کم یک زنگ درسی باید تعریف شود.");
        }
        else
        {
            for (int i = 0; i < lessons.Count; i++)
            {
                if (lessons[i].PeriodIndex != i + 1)
                    errors.Add($"شمارهٔ زنگ درسی باید به ترتیب از ۱ تا {lessons.Count} باشد؛ ردیف «{Label(lessons[i])}» شمارهٔ {lessons[i].PeriodIndex?.ToString() ?? "—"} دارد.");
            }

            var dupPeriods = lessons.Where(r => r.PeriodIndex is not null)
                .GroupBy(r => r.PeriodIndex!.Value).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            foreach (var d in dupPeriods)
                errors.Add($"شمارهٔ زنگ {d} بیش از یک بار تعریف شده است.");
        }

        // ردیف استراحت نباید PeriodIndex داشته باشد
        foreach (var r in list.Where(r => r.Kind != BellPeriodKind.Lesson && r.PeriodIndex is not null))
            errors.Add($"ردیف «{Label(r)}» از نوع استراحت است و نباید شمارهٔ زنگ درسی داشته باشد.");

        return errors;
    }

    private static string Label(Row r) => string.IsNullOrWhiteSpace(r.Title) ? $"ردیف {r.OrderIndex}" : r.Title;
}


/// <summary>
/// انتخاب و تفسیر الگوی ساعت‌بندی مؤثر یک روز (OR-06 TASK 03/04).
/// </summary>
public static class BellScheduleResolver
{
    /// <summary>
    /// اولویت انتخاب: «سال+روز» → «سال+همه‌روزها» → «پیش‌فرض+روز» → «پیش‌فرض همه‌روزها».
    /// </summary>
    public static List<SchoolBellPeriod> ResolveDay(IEnumerable<SchoolBellPeriod> all, Guid? yearId, int dayOfWeek)
    {
        var active = all.Where(p => p.IsActive && !p.IsDeleted).ToList();

        static List<SchoolBellPeriod> Order(List<SchoolBellPeriod> rows) =>
            rows.OrderBy(r => r.StartTime).ThenBy(r => r.OrderIndex).ToList();

        if (yearId is Guid y)
        {
            var yDay = active.Where(p => p.AcademicYearId == y && p.DayOfWeek == dayOfWeek).ToList();
            if (yDay.Count > 0) return Order(yDay);

            var yAll = active.Where(p => p.AcademicYearId == y && p.DayOfWeek == null).ToList();
            if (yAll.Count > 0) return Order(yAll);
        }

        var defDay = active.Where(p => p.AcademicYearId == null && p.DayOfWeek == dayOfWeek).ToList();
        if (defDay.Count > 0) return Order(defDay);

        var defAll = active.Where(p => p.AcademicYearId == null && p.DayOfWeek == null).ToList();
        return Order(defAll);
    }

    /// <summary>زنگ درسی در حال برگزاری در زمان محلی داده‌شده (null اگر خارج از زنگ‌ها باشد).</summary>
    public static int? CurrentLessonPeriod(IReadOnlyList<SchoolBellPeriod> dayRows, TimeSpan nowLocal)
    {
        var row = dayRows.FirstOrDefault(r =>
            r.Kind == BellPeriodKind.Lesson && r.PeriodIndex is not null
            && r.StartTime <= nowLocal && nowLocal < r.EndTime);
        return row?.PeriodIndex;
    }

    /// <summary>نخستین زنگ درسی پیشِ رو (شروع برابر یا بعد از زمان فعلی) یا null.</summary>
    public static int? NextLessonPeriod(IReadOnlyList<SchoolBellPeriod> dayRows, TimeSpan nowLocal)
    {
        var row = dayRows.Where(r => r.Kind == BellPeriodKind.Lesson && r.PeriodIndex is not null && r.StartTime >= nowLocal)
            .OrderBy(r => r.StartTime).FirstOrDefault();
        return row?.PeriodIndex;
    }

    /// <summary>بازهٔ زمانی یک زنگ درسی (null اگر تعریف نشده باشد).</summary>
    public static (TimeSpan Start, TimeSpan End)? LessonWindow(IReadOnlyList<SchoolBellPeriod> dayRows, int periodIndex)
    {
        var row = dayRows.FirstOrDefault(r => r.Kind == BellPeriodKind.Lesson && r.PeriodIndex == periodIndex);
        return row is null ? null : (row.StartTime, row.EndTime);
    }
}

