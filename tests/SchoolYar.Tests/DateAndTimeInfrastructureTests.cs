using SchoolYar.Domain.Services;

namespace SchoolYar.Tests;

/// <summary>
/// OR-06.3 TASK 01 — تست‌های متمرکز زیرساخت مشترک «تاریخ شمسی + ساعت → UTC»:
/// پارس ساعت با ارقام فارسی/عربی، ترکیب تاریخ شمسی+ساعت، اعتبارسنجی روز/کبیسه و تبدیل UTC↔شمسی برای فرم.
/// </summary>
public class DateAndTimeInfrastructureTests
{
    // ---------- TryParseTimeOfDay ----------

    [Theory]
    [InlineData("14:30", 14, 30, 0)]
    [InlineData("08:05", 8, 5, 0)]
    [InlineData("8:05", 8, 5, 0)]
    [InlineData("۱۴:۳۰", 14, 30, 0)]          // ارقام فارسی
    [InlineData("١٤:٣٠", 14, 30, 0)]          // ارقام عربی
    [InlineData("14:30:45", 14, 30, 45)]
    public void TryParseTimeOfDay_ParsesValidTimes(string input, int h, int m, int s)
    {
        Assert.True(PersianDateHelper.TryParseTimeOfDay(input, out var ts));
        Assert.Equal(new TimeSpan(h, m, s), ts);
    }

    [Fact]
    public void TryParseTimeOfDay_EmptyOrWhitespace_IsValidAndMidnight()
    {
        Assert.True(PersianDateHelper.TryParseTimeOfDay(null, out var ts1));
        Assert.Equal(TimeSpan.Zero, ts1);
        Assert.True(PersianDateHelper.TryParseTimeOfDay("   ", out var ts2));
        Assert.Equal(TimeSpan.Zero, ts2);
    }

    [Theory]
    [InlineData("25:00")]   // ساعت نامعتبر
    [InlineData("14:60")]   // دقیقه نامعتبر
    [InlineData("api")]
    [InlineData("۱۴:۶۰")]
    public void TryParseTimeOfDay_InvalidInput_ReturnsFalse(string input)
        => Assert.False(PersianDateHelper.TryParseTimeOfDay(input, out _));

    // ---------- TryParseJalaliLocalDateTime ----------

    [Fact]
    public void TryParseJalaliLocalDateTime_CombinesJalaliDayAndTime()
    {
        Assert.True(PersianDateHelper.TryParseJalaliLocalDateTime("1405/10/12", "14:30", out var local));
        Assert.Equal(14, local.Hour);
        Assert.Equal(30, local.Minute);
        // روز تقویم شمسی همان 1405/10/12 است (سال میلادی متناظر با دی‌ماه ۱۴۰۵ = ژانویهٔ ۲۰۲۷)
        Assert.Equal("1405/10/12", PersianDateHelper.ToJalaliString(local));
        Assert.Equal(2027, local.Year);
    }

    [Fact]
    public void TryParseJalaliLocalDateTime_WithoutTime_IsMidnight()
    {
        Assert.True(PersianDateHelper.TryParseJalaliLocalDateTime("1405/10/12", null, out var local));
        Assert.Equal(TimeSpan.Zero, local.TimeOfDay);
    }

    [Fact]
    public void TryParseJalaliLocalDateTime_InvalidDay_ReturnsFalse()
    {
        // ۱۴۰۴ کبیسه نیست → ۳۰ اسفند نامعتبر
        Assert.False(PersianDateHelper.TryParseJalaliLocalDateTime("1404/12/30", "10:00", out _));
        // ماه ۱۳ ناموجود
        Assert.False(PersianDateHelper.TryParseJalaliLocalDateTime("1405/13/01", null, out _));
    }

    [Fact]
    public void TryParseJalaliLocalDateTime_LeapYearEsfand30_Valid()
    {
        // ۱۴۰۳ کبیسه است → ۳۰ اسفند معتبر
        Assert.True(PersianDateHelper.TryParseJalaliLocalDateTime("1403/12/30", "23:00", out _));
    }

    [Fact]
    public void TryParseJalaliLocalDateTime_InvalidTime_ReturnsFalse()
    {
        Assert.False(PersianDateHelper.TryParseJalaliLocalDateTime("1405/10/12", "25:99", out _));
    }

    [Fact]
    public void TryParseJalaliLocalDateTime_AcceptsPersianDigits()
    {
        Assert.True(PersianDateHelper.TryParseJalaliLocalDateTime("۱۴۰۵/۱۰/۱۲", "۱۴:۳۰", out var local));
        Assert.Equal("1405/10/12", PersianDateHelper.ToJalaliString(local));
        Assert.Equal(14, local.Hour);
    }

    // ---------- TryJalaliDateTimeToUtc (تبدیل محلی → UTC واقعی) ----------

    [Fact]
    public void TryJalaliDateTimeToUtc_RoundTripsWithUtcToLocal()
    {
        Assert.True(PersianDateHelper.TryJalaliDateTimeToUtc("1405/10/12", "14:30", out var utc));
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
        var local = PersianDateHelper.UtcToLocal(utc);
        Assert.Equal("1405/10/12", PersianDateHelper.ToJalaliString(local));
        Assert.Equal("14:30", local.ToString("HH:mm"));
    }

    [Fact]
    public void TryJalaliDateTimeToUtc_UtcIsBehindLocalByTehranOffset()
    {
        // منطقهٔ زمانی Asia/Tehran (+03:30) — UTC باید با ساعت محلی اختلاف داشته باشد
        Assert.True(PersianDateHelper.TryJalaliDateTimeToUtc("1405/10/12", "14:30", out var utc));
        Assert.True(PersianDateHelper.TryJalaliDateTimeToUtc("1405/10/12", "00:00", out var midnightUtc));
        Assert.True(utc > midnightUtc);
        var localFromMidnight = PersianDateHelper.UtcToLocal(midnightUtc);
        Assert.Equal(new TimeOnly(0, 0), TimeOnly.FromDateTime(localFromMidnight));
    }

    [Fact]
    public void TryJalaliDateTimeToUtc_EmptyDate_DefaultsToToday()
        // قرارداد مستند TryResolveCalendarDay: ورودی خالی = «امروز» (موفق) — ساعت همچنان اعمال می‌شود
        => Assert.True(PersianDateHelper.TryJalaliDateTimeToUtc("", "14:30", out var utc));

    // ---------- UtcToJalaliDay / UtcToLocalTime (برای فرم ویرایش) ----------

    [Fact]
    public void UtcToJalaliDay_And_UtcToLocalTime_ProduceFormValues()
    {
        Assert.True(PersianDateHelper.TryJalaliDateTimeToUtc("1405/10/12", "09:45", out var utc));
        Assert.Equal("1405/10/12", PersianDateHelper.UtcToJalaliDay(utc));
        Assert.Equal("09:45", PersianDateHelper.UtcToLocalTime(utc));
    }
}
