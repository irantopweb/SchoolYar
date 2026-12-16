using System.Globalization;
using SchoolYar.Domain.Services;

namespace SchoolYar.Tests;

/// <summary>تست تبدیل تاریخ شمسی (بند 19.06): تبدیل، سال کبیسه، بازه و اعتبارسنجی.</summary>
public class PersianDateHelperTests
{
    [Theory]
    [InlineData("1404/05/10", true)]
    [InlineData("1404-05-10", true)]
    [InlineData("1404/5/10", true)]
    [InlineData("1404-13-01", false)] // ماه ۱۳ وجود ندارد
    [InlineData("1404-05-32", false)] // روز ۳۲ وجود ندارد
    [InlineData("1404-12-30", false)] // ۱۴۰۴ کبیسه نیست → ۳۰ اسفند نامعتبر
    [InlineData("1404-02-30", true)]  // ماه ۲ (اردیبهشت) ۳۱ روز دارد → معتبر
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("abc", false)]
    [InlineData("1404/05", false)]
    public void TryParseJalali_ValidatesInput(string? input, bool expected)
    {
        var result = PersianDateHelper.TryParseJalali(input, out _);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void TryParseJalali_LeapYear_Esfand30IsValid()
    {
        // ۱۴۰۳ کبیسه است → ۳۰ اسفند معتبر
        Assert.True(PersianDateHelper.TryParseJalali("1403-12-30", out var g));
        Assert.True(g > DateTime.MinValue);
    }

    [Fact]
    public void ToJalaliString_RoundTrips()
    {
        Assert.True(PersianDateHelper.TryParseJalali("1404/05/10", out var g));
        Assert.Equal("1404/05/10", PersianDateHelper.ToJalaliString(g));
    }

    [Fact]
    public void JalaliToUtc_StoresStandardTime()
    {
        // ایران GMT+3:30 ثابت است؛ نیمه‌شب تهران = 20:30 UTC روز قبل
        Assert.True(PersianDateHelper.TryParseJalali("1404/05/10", out var jalali));
        var utc = PersianDateHelper.JalaliToUtc(jalali);
        Assert.Equal(jalali.Date.AddHours(-3).AddMinutes(-30), utc);
    }

    [Fact]
    public void JalaliRangeToUtc_EndOfDayIsIncluded()
    {
        var (start, end) = PersianDateHelper.JalaliRangeToUtc("1404/05/10", "1404/05/10");
        Assert.True(start < end);
        // پایان بازه باید آخرین لحظه همان روز محلی (تهران) باشد
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time");
        var endLocal = TimeZoneInfo.ConvertTimeFromUtc(end, tz);
        Assert.Equal(23, endLocal.Hour);
        Assert.Equal(59, endLocal.Minute);
    }

    [Fact]
    public void ToJalaliDateTimeString_ConvertsToTehranTime()
    {
        // 2025-08-23 00:00 UTC = 03:30 تهران = ۱۴۰۴/۰۶/۰۱
        var result = PersianDateHelper.ToJalaliDateTimeString(new DateTime(2025, 8, 23, 0, 0, 0, DateTimeKind.Utc));
        Assert.StartsWith("1404/06/01 - 03:30", result);
    }

    // ---------- ارقام فارسی/عربی (باگ datepicker: ورودی با ارقام محلی) ----------

    [Theory]
    [InlineData("۱۴۰۵/۰۹/۲۵", true)]  // ارقام فارسی با اسلش
    [InlineData("۱۴۰۵-۰۹-۲۵", true)]  // ارقام فارسی با خط تیره
    [InlineData("۱۴۰۵/۹/۵", true)]    // ارقام فارسی بدون صفر پیشرو
    [InlineData("۱۴۰۵-۱۳-۰۱", false)] // ماه ۱۳ با ارقام فارسی همچنان نامعتبر
    public void TryParseJalali_PersianDigits(string? input, bool expected) =>
        Assert.Equal(expected, PersianDateHelper.TryParseJalali(input, out _));

    [Fact]
    public void TryParseJalali_ArabicIndicDigits()
    {
        // ارقام هندی-عربی (U+0660..U+0669) نیز باید پذیرفته شوند
        Assert.True(PersianDateHelper.TryParseJalali("١٤٠٥/٠٩/٢٥", out _));
    }

    // ---------- بازهٔ سال: رد کردن سال‌های غیرممکن (امضای باگ ۷۸۴-۰۷-۰۳) ----------

    [Theory]
    [InlineData("784-07-03", false)]   // خروجی باگ datepicker (میلادی پارس شده به شمسی)
    [InlineData("0784-07-03", false)]
    [InlineData("1299-01-01", false)]  // زیر بازهٔ مجاز
    [InlineData("1501-01-01", false)]  // بالای بازهٔ مجاز
    [InlineData("1300-01-01", true)]   // مرز پایین بازه
    [InlineData("1500-10-12", true)]   // مرز بالا (روز ۱۲ دی — در هر سالی معتبر)
    public void TryParseJalali_RejectsImpossibleYears(string input, bool expected) =>
        Assert.Equal(expected, PersianDateHelper.TryParseJalali(input, out _));

    // ---------- مرزهای سال شمسی ----------

    [Theory]
    [InlineData("1403-12-30", true)]   // ۱۴۰۳ کبیسه
    [InlineData("1404-12-30", false)]  // ۱۴۰۴ غیرکبیسه
    [InlineData("1405-12-30", false)]
    [InlineData("1407-12-30", false)]
    [InlineData("1408-12-30", true)]   // ۱۴۰۸ کبیسه
    [InlineData("1405-01-01", true)]   // نوروز
    public void TryParseJalali_YearBoundaries(string input, bool expected) =>
        Assert.Equal(expected, PersianDateHelper.TryParseJalali(input, out _));

    // ---------- TryResolveCalendarDay:حل ورودی تاریخ فرم‌ها ----------

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("1405-09-25", true)]
    [InlineData("1405/09/25", true)]
    [InlineData("۱۴۰۵/۰۹/۲۵", true)]
    [InlineData("2026-12-17", true)]   // ISO میلادی معتبر
    [InlineData("2026/12/17", true)]
    [InlineData("784-07-03", false)]   // امضای باگ: نباید پذیرفته شود
    [InlineData("abc", false)]
    [InlineData("2026-13-01", false)]  // ماه ۱۳ میلادی نامعتبر
    [InlineData("1405-09-32", false)]
    public void TryResolveCalendarDay_ValidatesAndDefaults(string? input, bool expected)
    {
        var ok = PersianDateHelper.TryResolveCalendarDay(input, out var day);
        Assert.Equal(expected, ok);
        if (!expected) Assert.Equal(default, day);
    }

    [Fact]
    public void TryResolveCalendarDay_EmptyResolvesToSchoolToday()
    {
        Assert.True(PersianDateHelper.TryResolveCalendarDay(null, out var day));
        Assert.Equal(PersianDateHelper.TodayInTimeZone(), day);
    }

    [Fact]
    public void TryResolveCalendarDay_JalaliWinsOverGregorianIso()
    {
        // «1405-09-25» باید شمسی تفسیر شود نه میلادی (ریشهٔ باگ ۷۸۴)
        Assert.True(PersianDateHelper.TryResolveCalendarDay("1405-09-25", out var day));
        var expected = new PersianCalendar().ToDateTime(1405, 9, 25, 0, 0, 0, 0);
        Assert.Equal(expected.Date, day);
    }

    [Fact]
    public void TryParseGregorianIsoDay_StrictFormatOnly()
    {
        Assert.True(PersianDateHelper.TryParseGregorianIsoDay("2026-12-17", out _));
        Assert.False(PersianDateHelper.TryParseGregorianIsoDay("17-12-2026", out _)); // قالب مبهم رد
        Assert.False(PersianDateHelper.TryParseGregorianIsoDay("784-07-03", out _));  // سال غیرممکن رد
        Assert.False(PersianDateHelper.TryParseGregorianIsoDay("", out _));
        Assert.True(PersianDateHelper.TryParseGregorianIsoDay("۲۰۲۶-۱۲-۱۷", out _)); // ارقام فارسی پس از نرمال‌سازی پذیرفته می‌شوند
    }
    [Fact]
    public void TryParseJalali_SlashSeparators()
    {
        // جداکننده اسلش (خروجی formatter کتابخانه datepicker) باید پذیرفته شود
        Assert.True(PersianDateHelper.TryParseJalali("1405" + '/' + "09" + '/' + "25", out _));
    }

    [Fact]
    public void TryParseGregorianIsoDay_SlashSeparators()
    {
        Assert.True(PersianDateHelper.TryParseGregorianIsoDay("2026" + '/' + "12" + '/' + "17", out _));
    }
}
