using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using Xunit;

namespace SchoolYar.Tests;

/// <summary>
/// Phase 6 (Student 360) — آزمون‌های سبک: قواعد انضباطی/تشویقی، نگاشت مجوزهای حساس،
/// نرمال‌سازی جست‌وجوی فارسی و رفت‌وبرگشت تاریخ شمسی (بدون دیتابیس).
/// </summary>
public class Phase6Student360Tests
{
    // ---------- رویدادهای انضباطی/تشویقی ----------
    [Theory]
    [InlineData(DisciplineEventType.Warning, "تذکر")]
    [InlineData(DisciplineEventType.Violation, "رویداد انضباطی")]
    [InlineData(DisciplineEventType.Reward, "تشویق")]
    [InlineData(DisciplineEventType.PositiveEvent, "رویداد مثبت")]
    public void DisciplineEventType_ToFa_CoversAllTypes(DisciplineEventType t, string expected)
        => Assert.Equal(expected, StudentDisciplineRecord.ToFa(t));

    [Fact]
    public void DisciplineEventType_BadgeClass_DistinguishesPositiveFromNegative()
    {
        Assert.Equal("status-danger", StudentDisciplineRecord.BadgeClass(DisciplineEventType.Violation));
        Assert.Equal("status-active", StudentDisciplineRecord.BadgeClass(DisciplineEventType.Reward));
        Assert.Equal("status-pending", StudentDisciplineRecord.BadgeClass(DisciplineEventType.Warning));
    }

    [Theory]
    [InlineData(DisciplineFollowUpStatus.Open, "باز")]
    [InlineData(DisciplineFollowUpStatus.FollowedUp, "پیگیری شد")]
    [InlineData(DisciplineFollowUpStatus.Closed, "بسته شد")]
    public void DisciplineRules_FollowUp_ToFa(DisciplineFollowUpStatus s, string expected)
        => Assert.Equal(expected, DisciplineRules.ToFa(s));

    [Fact]
    public void DisciplineRecord_Defaults_ArePrivate()
    {
        var r = new StudentDisciplineRecord
        {
            SchoolId = Guid.NewGuid(), StudentId = Guid.NewGuid(),
            Title = "t", Date = DateTime.UtcNow,
        };
        Assert.Equal(DisciplineEventType.Violation, r.EventType);
        Assert.Equal(DisciplineFollowUpStatus.Open, r.FollowUpStatus);
        Assert.False(r.CanParentView); // پیش‌فرض از والدین پنهان است
    }

    [Fact]
    public void DisciplineRules_IsParentVisible_OnlyWhenExplicitlyFlagged()
    {
        var r = new StudentDisciplineRecord
        {
            SchoolId = Guid.NewGuid(), StudentId = Guid.NewGuid(),
            Title = "t", Date = DateTime.UtcNow,
        };
        Assert.False(DisciplineRules.IsParentVisible(r));  // علامت‌ نخورده → پنهان
        r.CanParentView = true;
        Assert.True(DisciplineRules.IsParentVisible(r));  // صریحاً علامت‌خورده → قابل مشاهده
        r.IsDeleted = true;
        Assert.False(DisciplineRules.IsParentVisible(r)); // حذف‌شده → پنهان
    }

    [Fact]
    public void HealthRecord_Defaults_NotApproved()
    {
        var h = new StudentHealthRecord { SchoolId = Guid.NewGuid(), StudentId = Guid.NewGuid() };
        Assert.False(h.EmergencyInstructionsApproved);
        Assert.Null(h.ApprovedAt);
        Assert.Null(h.ApprovedByUserId);
        Assert.Null(h.AllergiesOrSensitivities);
    }
    // ---------- مجوزهای Phase 6 ----------
    [Fact]
    public void DisciplinePermissions_RoleMapping()
    {
        Assert.Contains(Permissions.StudentDisciplineManage, Permissions.DefaultRolePermissions[AppRoles.SchoolAdmin]);
        Assert.Contains(Permissions.StudentDisciplineManage, Permissions.DefaultRolePermissions[AppRoles.Principal]);
        // معاون انضباطی مالک طبیعی سوابق انضباطی است
        var deputy = Permissions.DefaultRolePermissions[AppRoles.DeputyDisciplinary];
        Assert.Contains(Permissions.StudentDisciplineView, deputy);
        Assert.Contains(Permissions.StudentDisciplineManage, deputy);
        // مشاور: فقط مشاهده
        var counselor = Permissions.DefaultRolePermissions[AppRoles.Counselor];
        Assert.Contains(Permissions.StudentDisciplineView, counselor);
        Assert.DoesNotContain(Permissions.StudentDisciplineManage, counselor);
        // معلمان و نقش‌های پرتال: هیچ‌کدام
        foreach (var role in new[] { AppRoles.Teacher, AppRoles.Parent, AppRoles.Student })
        {
            Assert.DoesNotContain(Permissions.StudentDisciplineView, Permissions.DefaultRolePermissions[role]);
            Assert.DoesNotContain(Permissions.StudentDisciplineManage, Permissions.DefaultRolePermissions[role]);
        }
    }

    [Fact]
    public void HealthData_GatedBySensitiveViewPermission()
    {
        // داده سلامت حساس است: دسترسی از طریق StudentSensitiveView (مجوز جداگانه ندارد)
        Assert.Contains(Permissions.StudentSensitiveView, Permissions.DefaultRolePermissions[AppRoles.SchoolAdmin]);
        Assert.Contains(Permissions.StudentSensitiveView, Permissions.DefaultRolePermissions[AppRoles.Counselor]);
        Assert.DoesNotContain(Permissions.StudentSensitiveView, Permissions.DefaultRolePermissions[AppRoles.Teacher]);
        Assert.DoesNotContain(Permissions.StudentSensitiveView, Permissions.DefaultRolePermissions[AppRoles.DeputyEducation]);
    }

    // ---------- نرمال‌سازی جست‌وجوی فارسی ----------
    [Fact]
    public void Normalizer_Digits_PersianAndArabicToLatin()
    {
        // Persian/Arabic digits -> Latin (explicit ASCII separators)
        var fa = "\u06F1\u06F4\u06F0\u06F4" + "/" + "\u06F0\u06F9" + "/" + "\u06F2\u06F5";
        Assert.Equal("1404" + "/" + "09" + "/" + "25", PersianSearchNormalizer.NormalizeDigits(fa));
        Assert.Equal("123", PersianSearchNormalizer.NormalizeDigits("\u0661\u0662\u0663"));
        Assert.Equal("007", PersianSearchNormalizer.NormalizeDigits("\u06F0\u06F0\u06F7"));
    }

    [Fact]
    public void Normalizer_Letters_Standardization()
    {
        Assert.Equal("\u06CC", PersianSearchNormalizer.NormalizeLetters("\u064A")); // ي عربی → ی فارسی
        Assert.Equal("\u06A9", PersianSearchNormalizer.NormalizeLetters("\u0643")); // ك عربی → ک فارسی
        Assert.Equal("\u0647", PersianSearchNormalizer.NormalizeLetters("\u0629")); // ة → ه
        Assert.Equal("a b", PersianSearchNormalizer.NormalizeLetters("a\u200Cb"));  // ZWNJ → فاصله
    }

    [Fact]
    public void Normalizer_FullNormalize_CombinesAndTrims()
    {
        Assert.Equal("14040925", PersianSearchNormalizer.Normalize(" ۱۴۰۴۰۹۲۵ "));
        Assert.Equal(string.Empty, PersianSearchNormalizer.Normalize("   "));
        Assert.Equal(string.Empty, PersianSearchNormalizer.Normalize(null!));
    }

    // ---------- Jalali date round-trip (discipline record date storage contract) ----------
    [Fact]
    public void DisciplineDate_JalaliRoundTrip()
    {
        // Hyphen-separated input (form format) is accepted
        Assert.True(PersianDateHelper.TryParseJalali("1404-05-10", out var day));
        var round = PersianDateHelper.ToJalaliString(day.Date);
        // Normalize separator (slash or hyphen) to remove ambiguity
        Assert.Matches(@"^1404\.05\.10$", round.Replace('/', '.').Replace('-', '.'));
        // Round-trip: reconstructed string re-parses to the same day
        Assert.True(PersianDateHelper.TryParseJalali(round, out var day2));
        Assert.Equal(day.Date, day2.Date);
        // Invalid input (month/day out of range) is rejected
        Assert.False(PersianDateHelper.TryParseJalali("1404-13-40", out _));
    }
}
