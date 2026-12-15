using System.Globalization;

namespace SchoolYar.Domain.Services;

/// <summary>
/// تبدیل تاریخ شمسی ↔ میلادی بر پایه <see cref="PersianCalendar"/> داخلی .NET.
/// ذخیره‌سازی همیشه میلادی/UTC است و تبدیل فقط در مرز نمایش/ورود انجام می‌شود (بند 17.03).
/// </summary>
public static class PersianDateHelper
{
    private static readonly PersianCalendar Cal = new();

    public static CultureInfo FaIr => new("fa-IR");

    /// <summary>تبدیل تاریخ شمسی «1404/09/22» به تاریخ میلادی (بدون زمان).</summary>
    public static bool TryParseJalali(string? input, out DateTime gregorian)
    {
        gregorian = default;
        if (string.IsNullOrWhiteSpace(input)) return false;
        var parts = input.Trim().Replace('/', '-').Replace(' ', '-').Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3) return false;
        if (!int.TryParse(parts[0], out var jy) || !int.TryParse(parts[1], out var jm) || !int.TryParse(parts[2], out var jd))
            return false;
        if (jm is < 1 or > 12 || jd is < 1 or > 31 || jy is < 1000 or > 1600) return false;
        try
        {
            // اعتبارسنجی روز بر اساس تعداد روزهای واقعی آن ماه (اسفند در سال کبیسه)
            var daysInMonth = Cal.GetDaysInMonth(jy, jm);
            if (jd > daysInMonth) return false;
            gregorian = Cal.ToDateTime(jy, jm, jd, 0, 0, 0, 0);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    /// <summary>تبدیل میلادی به رشته شمسی «1404/09/22».</summary>
    public static string ToJalaliString(DateTime date)
    {
        var d = date.Date;
        return $"{Cal.GetYear(d):D4}/{Cal.GetMonth(d):D2}/{Cal.GetDayOfMonth(d):D2}";
    }

    /// <summary>تبدیل میلادی به «1404/09/22 - 14:35» برای نمایش.</summary>
    public static string ToJalaliDateTimeString(DateTime utcDate, string timeZoneId = "Asia/Tehran")
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(
            timeZoneId == "Asia/Tehran" ? "Iran Standard Time" : timeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(
            utcDate.Kind == DateTimeKind.Utc ? utcDate : DateTime.SpecifyKind(utcDate, DateTimeKind.Utc), tz);
        var d = local;
        return $"{Cal.GetYear(d):D4}/{Cal.GetMonth(d):D2}/{Cal.GetDayOfMonth(d):D2} - {d:HH:mm}";
    }

    /// <summary>تبدیل تاریخ ورودی شمسی کاربر به UTC (نیمه‌شب منطقه زمانی مدرسه).</summary>
    public static DateTime JalaliToUtc(DateTime jalaliDateAsLocal, string timeZoneId = "Asia/Tehran")
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(
            timeZoneId == "Asia/Tehran" ? "Iran Standard Time" : timeZoneId);
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(jalaliDateAsLocal.Date, DateTimeKind.Unspecified), tz);
    }

    /// <summary>نام فارسی روز هفته (شنبه تا جمعه).</summary>
    public static string DayOfWeekFa(DayOfWeek dow) => dow switch
    {
        DayOfWeek.Saturday => "شنبه",
        DayOfWeek.Sunday => "یکشنبه",
        DayOfWeek.Monday => "دوشنبه",
        DayOfWeek.Tuesday => "سه‌شنبه",
        DayOfWeek.Wednesday => "چهارشنبه",
        DayOfWeek.Thursday => "پنجشنبه",
        DayOfWeek.Friday => "جمعه",
        _ => dow.ToString(),
    };

    /// <summary>
    /// تاریخ روز جاری در منطقه زمانی مدرسه (Gregorian، نیمه‌شب، Kind=Unspecified).
    /// برای مقایسه با «روز تقویمی» رکوردهای عملیاتی مثل حضور و غیاب.
    /// </summary>
    public static DateTime TodayInTimeZone(string timeZoneId = "Asia/Tehran")
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(
            timeZoneId == "Asia/Tehran" ? "Iran Standard Time" : timeZoneId);
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz).Date;
    }

    /// <summary>شروع و پایان بازه شمسی به UTC (برای فیلترهای جستجو).</summary>
    public static (DateTime StartUtc, DateTime EndUtc) JalaliRangeToUtc(string? fromJalali, string? toJalali, string timeZoneId = "Asia/Tehran")
    {
        var start = TryParseJalali(fromJalali, out var f) ? JalaliToUtc(f, timeZoneId) : DateTime.MinValue;
        var end = TryParseJalali(toJalali, out var t)
            ? JalaliToUtc(t, timeZoneId).AddDays(1).AddTicks(-1)
            : DateTime.MaxValue;
        return (start, end);
    }
}