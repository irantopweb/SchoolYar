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

    /// <summary>اگر مقدار داشته باشد، این ردیف متعلق به یک الگوی تاریخ‌محور (تعطیلی/امتحانات/تغییر موقت) است.</summary>
    public Guid? OverrideId { get; set; }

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
        // ردیف‌های متعلق به استثناهای تاریخ‌محور در الگوی عادی وارد نمی‌شوند
        var active = all.Where(p => p.IsActive && !p.IsDeleted && p.OverrideId == null).ToList();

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

    /// <summary>
    /// حل الگوی مؤثر یک تاریخ: ابتدا استثناهای تاریخ‌محور (تعطیلی/امتحانات/تغییر موقت) و در نبود آن‌ها الگوی عادی مدرسه.
    /// تعطیلی = بدون زنگ (IsHoliday=true)؛ الگوی استثنا فقط ردیف‌های متصل به همان استثنا را برمی‌گرداند.
    /// </summary>
    public static BellDayPattern ResolveForDate(
        IEnumerable<SchoolBellPeriod> allPeriods,
        IEnumerable<SchoolBellScheduleOverride> overrides,
        Guid? yearId, int dayOfWeek, DateTime date)
    {
        var hit = BellScheduleOverrideRules.PickForDate(overrides, yearId, date);
        if (hit is not null)
        {
            if (hit.Kind == BellScheduleOverrideKind.Holiday)
                return new BellDayPattern([], hit, IsHoliday: true);

            var rows = allPeriods
                .Where(p => p.OverrideId == hit.Id && p.IsActive && !p.IsDeleted)
                .OrderBy(r => r.StartTime).ThenBy(r => r.OrderIndex).ToList();
            return new BellDayPattern(rows, hit, IsHoliday: false);
        }

        return new BellDayPattern(ResolveDay(allPeriods, yearId, dayOfWeek), null, IsHoliday: false);
    }
}


/// <summary>نوع استثنای تاریخ‌محور ساعت‌بندی (OR-06 TASK 03).</summary>
public enum BellScheduleOverrideKind
{
    /// <summary>روز تعطیل (هیچ زنگی برگزار نمی‌شود)</summary>
    Holiday = 0,
    /// <summary>برنامهٔ ویژهٔ امتحانات</summary>
    Exam = 1,
    /// <summary>تغییر موقت/اضطراری ساعت‌ها</summary>
    Temporary = 2,
}

/// <summary>برچسب‌های فارسی نوع استثنا.</summary>
public static class BellScheduleOverrideKindFa
{
    public static string ToFa(BellScheduleOverrideKind kind) => kind switch
    {
        BellScheduleOverrideKind.Holiday => "روز تعطیل",
        BellScheduleOverrideKind.Exam => "برنامهٔ امتحانات",
        BellScheduleOverrideKind.Temporary => "تغییر موقت",
        _ => "—",
    };
}

/// <summary>
/// استثنای تاریخ‌محور ساعت‌بندی: تعطیلی، برنامهٔ امتحانات یا تغییر موقت در یک بازهٔ تاریخ.
/// ردیف‌های ساعت این الگو از طریق <see cref="SchoolBellPeriod.OverrideId"/> به آن متصل می‌شوند.
/// </summary>
public class SchoolBellScheduleOverride : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }

    /// <summary>اگر null باشد، برای همهٔ سال‌ها اعمال می‌شود.</summary>
    public Guid? AcademicYearId { get; set; }

    public BellScheduleOverrideKind Kind { get; set; } = BellScheduleOverrideKind.Holiday;

    public string Title { get; set; } = string.Empty;

    /// <summary>تاریخ شروع اعتبار (روز تقویمی، بدون ساعت).</summary>
    public DateTime FromDate { get; set; }

    /// <summary>تاریخ پایان اعتبار (شاملِ همین روز).</summary>
    public DateTime ToDate { get; set; }

    public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>قواعد خالص استثناهای ساعت‌بندی.</summary>
public static class BellScheduleOverrideRules
{
    /// <summary>اعتبارسنجی عنوان و بازهٔ تاریخ؛ خروجی فهرست پیام‌های فارسی خطا.</summary>
    public static List<string> Validate(string? title, DateTime fromDate, DateTime toDate)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(title)) errors.Add("عنوان استثنا نمی‌تواند خالی باشد.");
        if (toDate.Date < fromDate.Date) errors.Add("تاریخ پایان نباید قبل از تاریخ شروع باشد.");
        return errors;
    }

    /// <summary>آیا این استثنا در تاریخ داده‌شده فعال است (با رعایت سال تحصیلی)؟</summary>
    public static bool Covers(SchoolBellScheduleOverride o, Guid? yearId, DateTime date)
    {
        if (!o.IsActive || o.IsDeleted) return false;
        if (o.AcademicYearId is Guid y && yearId is Guid current && y != current) return false;
        var d = date.Date;
        return o.FromDate.Date <= d && d <= o.ToDate.Date;
    }

    /// <summary>
    /// انتخاب استثنای مؤثر در یک تاریخ: از میان استثناهای پوشاننده، جدیدترین بازه (بزرگ‌ترین FromDate) اولویت دارد.
    /// </summary>
    public static SchoolBellScheduleOverride? PickForDate(IEnumerable<SchoolBellScheduleOverride> overrides, Guid? yearId, DateTime date)
        => overrides.Where(o => Covers(o, yearId, date))
                    .OrderByDescending(o => o.FromDate).ThenByDescending(o => o.CreatedAt)
                    .FirstOrDefault();
}

/// <summary>نتیجهٔ تعیین الگوی یک روز: ردیف‌ها + استثنای مؤثر (اگر باشد).</summary>
public sealed record BellDayPattern(List<SchoolBellPeriod> Rows, SchoolBellScheduleOverride? Override, bool IsHoliday)
{
    public bool HasSchedule => Rows.Count > 0;
    public string? OverrideTitleFa => Override?.Title;
}


/// <summary>
/// وضعیت یک زنگ/جلسه در روز جاری (OR-06.1 TASK 02).
/// تفکیک: زمان‌بندی‌نشده ≠ تعطیل ≠ لغوشده؛ پایان ساعت به‌تنهایی «برگزارشده» نیست.
/// </summary>
public enum LessonTimeState
{
    /// <summary>زمان‌بندی نشده: الگوی ساعت‌بندی تعریف نشده یا این زنگ در الگو نیست</summary>
    NotScheduled = 0,
    /// <summary>پیش رو (هنوز آغاز نشده)</summary>
    Upcoming = 1,
    /// <summary>در حال برگزاری (بین شروع و پایان تعریف‌شده)</summary>
    Ongoing = 2,
    /// <summary>پایان زمان برنامه‌ریزی‌شده — تأیید برگزاری واقعی هنوز ثبت نشده</summary>
    ScheduledEnded = 3,
    /// <summary>برگزارشدهٔ تأییدشده (حضور برای آن کلاس/روز ثبت شده)</summary>
    ConfirmedHeld = 4,
    /// <summary>لغوشده (دلیل صریح لغو)</summary>
    Cancelled = 5,
    /// <summary>تعطیل (استثنای تعطیلی تاریخ‌محور)</summary>
    Holiday = 6,
    /// <summary>جابه‌جاشده</summary>
    Rescheduled = 7,
}

/// <summary>برچسب و کلاس وضعیت فارسی زنگ.</summary>
public static class LessonTimeStateFa
{
    public static string ToFa(LessonTimeState s) => s switch
    {
        LessonTimeState.NotScheduled => "زمان‌بندی نشده",
        LessonTimeState.Ongoing => "در حال برگزاری",
        LessonTimeState.ScheduledEnded => "پایان ساعت (تأییدنشده)",
        LessonTimeState.ConfirmedHeld => "برگزارشده",
        LessonTimeState.Cancelled => "لغوشده",
        LessonTimeState.Holiday => "تعطیل",
        LessonTimeState.Rescheduled => "جابه‌جاشده",
        _ => "پیش رو",
    };

    public static string BadgeClass(LessonTimeState s) => s switch
    {
        LessonTimeState.Ongoing => "status-active",
        LessonTimeState.ConfirmedHeld => "status-active",
        LessonTimeState.ScheduledEnded => "status-neutral",
        LessonTimeState.NotScheduled => "status-neutral",
        LessonTimeState.Cancelled => "status-danger",
        LessonTimeState.Holiday => "status-pending",
        LessonTimeState.Rescheduled => "status-info",
        _ => "status-info",
    };
}

/// <summary>قواعد زمانی زنگ‌ها: وضعیت هر زنگ و بازهٔ روز آموزشی (OR-06 TASK 03/04 · OR-06.1 TASK 02).</summary>
public static class BellScheduleTimingRules
{
    /// <summary>
    /// وضعیت یک زنگ بر پایهٔ الگوی ساعت‌بندی، زمان محلی، تعطیلی و تأیید حضور.
    /// - نبود الگوی ساعت‌بندی یا نبود ردیف این زنگ ⇒ زمان‌بندی‌نشده (نه لغوشده)
    /// - تعطیلی تاریخ‌محور ⇒ تعطیل
    /// - پایان ساعت به‌تنهایی ⇒ پایان زمان برنامه‌ریزی‌شده (نه برگزارشدهٔ تأییدشده)
    /// </summary>
    public static LessonTimeState LessonState(
        IReadOnlyList<SchoolBellPeriod> dayRows, int periodIndex, TimeSpan nowLocal,
        bool isHoliday = false, bool attendanceConfirmed = false, bool rescheduled = false)
    {
        if (isHoliday) return LessonTimeState.Holiday;
        var row = dayRows.FirstOrDefault(r => r.Kind == BellPeriodKind.Lesson && r.PeriodIndex == periodIndex);
        if (row is null) return LessonTimeState.NotScheduled;
        if (rescheduled) return LessonTimeState.Rescheduled;
        if (nowLocal >= row.EndTime)
            return attendanceConfirmed ? LessonTimeState.ConfirmedHeld : LessonTimeState.ScheduledEnded;
        if (nowLocal >= row.StartTime) return LessonTimeState.Ongoing;
        return LessonTimeState.Upcoming;
    }

    /// <summary>بازهٔ روز آموزشی (شروع نخستین ردیف تا پایان آخرین ردیف) یا null اگر الگویی نباشد.</summary>
    public static (TimeSpan Start, TimeSpan End)? DayWindow(IReadOnlyList<SchoolBellPeriod> dayRows)
    {
        if (dayRows.Count == 0) return null;
        return (dayRows.Min(r => r.StartTime), dayRows.Max(r => r.EndTime));
    }
}

