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
}