using System.Globalization;
using System.Text.RegularExpressions;

namespace SchoolYar.Domain.Services;

/// <summary>
/// تبدیل تاریخ شمسی ↔ میلادی بر پایه <see cref="PersianCalendar"/> داخلی .NET.
/// ذخیره‌سازی همیشه میلادی/UTC است و تبدیل فقط در مرز نمایش/ورود انجام می‌شود (بند 17.03).
/// </summary>
public static class PersianDateHelper
{
    private static readonly PersianCalendar Cal = new();

    // ===================== سرویس مرکزی زمان/تاریخ (Phase 3.2 §2) =====================

    /// <summary>منطقهٔ زمانی پیش‌فرض مدرسه — از تنظیمات <c>School:TimeZoneId</c> در Startup خوانده می‌شود.
    /// همهٔ تبدیل‌های زمانی محصول از این مقدار پیروی می‌کنند و قابل تغییر هستند.</summary>
    public static string DefaultTimeZoneId { get; set; } = "Asia/Tehran";

    /// <summary>منطقهٔ زمانی مدرسه را با شناسهٔ IANA یا Windows Resolve می‌کند (پیش‌فرض: ایران).</summary>
    private static TimeZoneInfo ResolveZone(string? timeZoneId = null)
    {
        var id = string.IsNullOrWhiteSpace(timeZoneId) ? DefaultTimeZoneId : timeZoneId!;
        try
        {
            return id is "Asia/Tehran" or "Tehran" or "Iran Standard Time"
                ? TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time")
                : TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time");
        }
    }

    /// <summary>زمان محلی مدرسه (با ساعت) → UTC واقعی. برای رخداد‌های ساعت‌دار؛
    /// برای تاریخ‌های بدون ساعت (مانند تولد) از <see cref="JalaliToUtc"/> استفاده شود.</summary>
    public static DateTime LocalToUtc(DateTime localAsSchoolTime, string? timeZoneId = null)
        => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localAsSchoolTime, DateTimeKind.Unspecified), ResolveZone(timeZoneId));

    /// <summary>UTC واقعی → زمان محلی مدرسه (برای نمایش). ورودی باید UTC واقعی باشد.</summary>
    public static DateTime UtcToLocal(DateTime utcDate, string? timeZoneId = null)
        => TimeZoneInfo.ConvertTimeFromUtc(
            utcDate.Kind == DateTimeKind.Utc ? utcDate : DateTime.SpecifyKind(utcDate, DateTimeKind.Utc),
            ResolveZone(timeZoneId));

    public static CultureInfo FaIr => new("fa-IR");

    /// <summary>تبدیل ارقام فارسی (۰-۹) و هندی-عربی (٠-٩) به ASCII؛ ورودی کلاینت/موبایل ممکن است ارقام محلی داشته باشد.</summary>
    private static string NormalizeDigits(string input)
    {
        var sb = new System.Text.StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch >= '۰' && ch <= '۹') sb.Append((char)('0' + (ch - '۰')));
            else if (ch >= '٠' && ch <= '٩') sb.Append((char)('0' + (ch - '٠')));
            else sb.Append(ch);
        }
        return sb.ToString();
    }

    /// <summary>تبدیل تاریخ شمسی «1404/09/22» به تاریخ میلادی (بدون زمان). ارقام فارسی/عربی نیز پذیرفته می‌شوند.</summary>
    public static bool TryParseJalali(string? input, out DateTime gregorian)
    {
        gregorian = default;
        if (string.IsNullOrWhiteSpace(input)) return false;
        var normalized = NormalizeDigits(input.Trim());
        var parts = normalized.Replace('/', '-').Replace(' ', '-').Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3) return false;
        if (!int.TryParse(parts[0], out var jy) || !int.TryParse(parts[1], out var jm) || !int.TryParse(parts[2], out var jd))
            return false;
        // بازهٔ سال واقع‌بینانه برای عملیات مدرسه: ۱۳۰۰–۱۵۰۰ (رد کردن سال‌های غیرممکن مثل ۷۸۴)
        if (jm is < 1 or > 12 || jd is < 1 or > 31 || jy is < 1300 or > 1500) return false;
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

    /// <summary>
    /// پارس فقط-ISO میلادی (yyyy-MM-dd یا yyyy/MM/dd با سال ۱۹۰۰–۲۱۰۰ میلادی).
    /// جایگزین <see cref="DateTime.TryParse"/> عمومی می‌شود تا سال‌های غیرممکن (مثل ۷۸۴)
    /// و قالب‌های مبهم پذیرفته نشوند.
    /// </summary>
    public static bool TryParseGregorianIsoDay(string? input, out DateTime gregorian)
    {
        gregorian = default;
        if (string.IsNullOrWhiteSpace(input)) return false;
        var normalized = NormalizeDigits(input.Trim());
        if (!Regex.IsMatch(normalized, @"^\d{4}[-/.]\d{1,2}[-/.]\d{1,2}$")) return false;
        var iso = normalized.Replace('/', '-').Replace('.', '-');
        if (!DateTime.TryParseExact(iso, "yyyy-M-d", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            return false;
        // توجه: این بازه «میلادی» است (نه شمسی) — عملیات مدرسه در سدهٔ ۲۰–۲۱ میلادی
        if (parsed.Year is < 1900 or > 2100) return false;
        gregorian = parsed.Date;
        return true;
    }

    /// <summary>
    /// حل ورودی تاریخ کاربر (شمسی در اولویت، سپس ISO میلادی سخت‌گیرانه) به «روز تقویمی».
    /// ورودی خالی = امروز منطقهٔ زمانی مدرسه (موفق)؛ ورودی غیرخالیِ نامعتبر = ناموفق (خطای صریح).
    /// </summary>
    public static bool TryResolveCalendarDay(string? input, out DateTime day)
    {
        day = default;
        if (string.IsNullOrWhiteSpace(input))
        {
            day = TodayInTimeZone();
            return true;
        }
        if (TryParseJalali(input, out var jalali)) { day = jalali.Date; return true; }
        if (TryParseGregorianIsoDay(input, out var iso)) { day = iso; return true; }
        return false;
    }

    /// <summary>تبدیل میلادی به رشته شمسی «1404/09/22».</summary>
    public static string ToJalaliString(DateTime date)
    {
        var d = date.Date;
        return $"{Cal.GetYear(d):D4}/{Cal.GetMonth(d):D2}/{Cal.GetDayOfMonth(d):D2}";
    }

    /// <summary>تبدیل میلادی به «1404/09/22 - 14:35» برای نمایش.</summary>
    public static string ToJalaliDateTimeString(DateTime utcDate, string? timeZoneId = null)
    {
        var tz = ResolveZone(timeZoneId);
        var local = TimeZoneInfo.ConvertTimeFromUtc(
            utcDate.Kind == DateTimeKind.Utc ? utcDate : DateTime.SpecifyKind(utcDate, DateTimeKind.Utc), tz);
        var d = local;
        return $"{Cal.GetYear(d):D4}/{Cal.GetMonth(d):D2}/{Cal.GetDayOfMonth(d):D2} - {d:HH:mm}";
    }

    /// <summary>تبدیل تاریخ ورودی شمسی کاربر به UTC (نیمه‌شب منطقه زمانی مدرسه).</summary>
    public static DateTime JalaliToUtc(DateTime jalaliDateAsLocal, string? timeZoneId = null)
    {
        var tz = ResolveZone(timeZoneId);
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
    public static DateTime TodayInTimeZone(string? timeZoneId = null)
    {
        var tz = ResolveZone(timeZoneId);
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz).Date;
    }

    /// <summary>شروع و پایان بازه شمسی به UTC (برای فیلترهای جستجو).</summary>
    public static (DateTime StartUtc, DateTime EndUtc) JalaliRangeToUtc(string? fromJalali, string? toJalali, string? timeZoneId = null)
    {
        var start = TryParseJalali(fromJalali, out var f) ? JalaliToUtc(f, timeZoneId) : DateTime.MinValue;
        var end = TryParseJalali(toJalali, out var t)
            ? JalaliToUtc(t, timeZoneId).AddDays(1).AddTicks(-1)
            : DateTime.MaxValue;
        return (start, end);
    }

    // ===================== OR-06.3 TASK 01: زیرساخت مشترک تاریخ+ساعت (شمسی → UTC) =====================

    /// <summary>
    /// پارس ساعت ورودی کاربر («HH:mm» یا «HH:mm:ss»، ارقام فارسی/عربی پذیرفته) به <see cref="TimeSpan"/>.
    /// ورودی خالی = بدون ساعت (خروجی null با success=true)؛ ورودی نامعتبر = success=false (رد، نه نادیده‌گرفتن).
    /// </summary>
    public static bool TryParseTimeOfDay(string? input, out TimeSpan time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(input)) return true; // خالی به‌معنی «بدون ساعت» — موفق
        var text = NormalizeDigits(input.Trim()).Replace('٫', ':').Replace('：', ':');
        if (text.Length == 0) return true;
        if (!TimeSpan.TryParseExact(text, new[] { @"hh\:mm", @"hh\:mm\:ss", @"h\:mm" },
                CultureInfo.InvariantCulture, TimeSpanStyles.None, out var ts))
            return false;
        if (ts < TimeSpan.Zero || ts >= TimeSpan.FromDays(1)) return false;
        time = ts;
        return true;
    }

    /// <summary>
    /// حل «تاریخ شمسی + ساعت» ورودی کاربر به یک «زمان محلی مدرسه» (Gregorian، Kind=Unspecified).
    /// - تاریخ: شمسی اولویت دارد (ارقام فارسی/عربی، اعتبارسنجی روز/کبیسه)؛ سپس ISO میلادی سخت‌گیرانه.
    /// - ساعت: خالی = نیمه‌شب (رفتار قدیمی)؛ نامعتبر = success=false (ورودی رد می‌شود — تشخیص اشتباه تأخیر ممنوع است).
    /// این تابع مبدأ مشترک همهٔ فرم‌های تاریخ‌شمسیِ ساعت‌دار است.
    /// </summary>
    public static bool TryParseJalaliLocalDateTime(string? dateJalali, string? timeOfDay, out DateTime localDateTime)
    {
        localDateTime = default;
        if (!TryResolveCalendarDay(dateJalali, out var day)) return false;
        if (!TryParseTimeOfDay(timeOfDay, out var t)) return false;
        localDateTime = day.Date + t;
        return true;
    }

    /// <summary>
    /// حل «تاریخ شمسی + ساعت» به UTC واقعی. خروجی = <see cref="LocalToUtc"/> از نتیجهٔ
    /// <see cref="TryParseJalaliLocalDateTime"/>؛ ورودی نامعتبر (روز/کبیسه/ساعت) → success=false.
    /// </summary>
    public static bool TryJalaliDateTimeToUtc(string? dateJalali, string? timeOfDay, out DateTime utc,
        string? timeZoneId = null)
    {
        utc = default;
        if (!TryParseJalaliLocalDateTime(dateJalali, timeOfDay, out var local)) return false;
        utc = LocalToUtc(local, timeZoneId);
        return true;
    }

    /// <summary>
    /// تبدیل UTC به «تاریخ شمسی» برای نمایش در فرم (هم‌راستا با ورودی‌های شمسی) — یک تاریخ روز تقویمی محلی.
    /// </summary>
    public static string UtcToJalaliDay(DateTime utcDate, string? timeZoneId = null)
        => ToJalaliString(UtcToLocal(utcDate, timeZoneId));

    /// <summary>
    /// تبدیل UTC به «ساعت محلی» با قالب HH:mm برای نمایش در فیلد ساعت فرم.
    /// </summary>
    public static string UtcToLocalTime(DateTime utcDate, string? timeZoneId = null)
        => UtcToLocal(utcDate, timeZoneId).ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>
    /// OR-07.2.3 TASK 01: پارس «زمان‌های پیشنهادی» (CSV چندخطی شمسی: هر خط «yyyy/MM/dd HH:mm» یا «yyyy/MM/dd اینجا;ساعت»).
    /// خروجی: فهرست زمان‌های معتبر به UTC؛ خط‌های نامعتبر نادیده گرفته می‌شوند (تشخیص غلط زمان ممنوع است).
    /// اگر یک خط «تاریخ بدون ساعت» باشد، نیمه‌شب محلی در نظر گرفته می‌شود (رفتار موجود PersianDateHelper).
    /// </summary>
    public static List<DateTime> ParseSlotsCsvToUtc(string? csv, string? timeZoneId = null)
    {
        var result = new List<DateTime>();
        if (string.IsNullOrWhiteSpace(csv)) return result;
        foreach (var raw in csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var line = raw.Trim();
            var semi = line.IndexOf(';');
            var part = semi >= 0 ? line[..semi].Trim() : line;
            if (string.IsNullOrWhiteSpace(part)) continue;
            var tokens = part.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var datePart = tokens.Length > 0 ? tokens[0] : null;
            var timePart = tokens.Length > 1 ? tokens[1] : null;
            if (TryJalaliDateTimeToUtc(datePart, timePart, out var utc, timeZoneId)) result.Add(utc);
        }
        return result;
    }

    /// <summary>
    /// OR-07.2.3 TASK 01: اولین زمان معتبر از CSV پیشنهادی (رفتار مشترک یکسان در والد/معلم/مدیر).
    /// </summary>
    public static DateTime? FirstSlotUtc(string? csv, string? timeZoneId = null)
    {
        var all = ParseSlotsCsvToUtc(csv, timeZoneId);
        return all.Count > 0 ? all[0] : null;
    }
}