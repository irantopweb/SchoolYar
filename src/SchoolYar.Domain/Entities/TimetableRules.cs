namespace SchoolYar.Domain.Entities;

/// <summary>
/// قواعد خالص برنامه هفتگی (بدون EF/HTTP، قابل تست):
/// اعتبار ordinal زنگ، تداخل کلاس و تداخل آموزش‌دهنده، و گروه‌بندی برای نمای هفتگی.
/// </summary>
public static class TimetableRules
{
    public const int MinPeriods = 1;
    public const int MaxPeriods = 8;

    /// <summary>نام فارسی روز هفته از ordinal (0=شنبه).</summary>
    public static string DayFa(int day) => day switch
    {
        0 => "شنبه", 1 => "یکشنبه", 2 => "دوشنبه", 3 => "سه‌شنبه",
        4 => "چهارشنبه", 5 => "پنجشنبه", 6 => "جمعه",
        _ => day.ToString(),
    };

    public static bool IsValidPeriod(int period) => period >= MinPeriods && period <= MaxPeriods;
    public static bool IsValidDay(int day) => day >= 0 && day <= 6;

    /// <summary>تداخل کلاس: همان کلاس، همان روز+زنگ در یک اسلات دیگر.</summary>
    public static IEnumerable<ScheduleSlot> ClassConflicts(IEnumerable<ScheduleSlot> existing, ScheduleSlot candidate)
        => existing.Where(s => s.Id != candidate.Id
            && s.ClassroomId == candidate.ClassroomId
            && s.DayOfWeek == candidate.DayOfWeek
            && s.PeriodIndex == candidate.PeriodIndex);

    /// <summary>تداخل آموزش‌دهنده: همان معلم، همان روز+زنگ در کلاس دیگر.</summary>
    public static IEnumerable<ScheduleSlot> TeacherConflicts(IEnumerable<ScheduleSlot> existing, ScheduleSlot candidate)
        => existing.Where(s => s.Id != candidate.Id
            && candidate.TeacherStaffId.HasValue
            && s.TeacherStaffId == candidate.TeacherStaffId
            && s.DayOfWeek == candidate.DayOfWeek
            && s.PeriodIndex == candidate.PeriodIndex);

    /// <summary>گروه‌بندی اسلات‌ها بر اساس روز برای رندر شبکه هفتگی.</summary>
    public static Dictionary<int, List<ScheduleSlot>> ByDay(IEnumerable<ScheduleSlot> slots)
        => slots.GroupBy(s => s.DayOfWeek)
                .ToDictionary(g => g.Key, g => g.OrderBy(s => s.PeriodIndex).ToList());
}