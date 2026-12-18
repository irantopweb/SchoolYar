using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

public enum SchoolType
{
    /// <summary>دولتی</summary>
    Public = 0,
    /// <summary>غیردولتی (هیئت امنایی/غیرانتفاعی)</summary>
    Private = 1,
}

/// <summary>جنسیت پذیرش مدرسه.</summary>
public enum SchoolAdmissionGender
{
    Mixed = 0,
    Boys = 1,
    Girls = 2,
}

/// <summary>شیفت کاری مدرسه.</summary>
public enum SchoolShift
{
    Morning = 0,
    Afternoon = 1,
    FullDay = 2,
}

public static class SchoolProfileFa
{
    public static string ToFa(SchoolAdmissionGender g) => g switch
    {
        SchoolAdmissionGender.Boys => "پسرانه",
        SchoolAdmissionGender.Girls => "دخترانه",
        _ => "ترکیبی",
    };
    public static string ToFa(SchoolShift s) => s switch
    {
        SchoolShift.Afternoon => "عصر",
        SchoolShift.FullDay => "همه‌روز (صبح و عصر)",
        _ => "صبح",
    };
}

/// <summary>مدرسه؛ واحد اصلی جداسازی اطلاعات (Tenant).</summary>
public class School : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? ShortName { get; set; }
    public SchoolType Type { get; set; }
    /// <summary>سطوح تحصیلی: Elementary / Secondary1 / Secondary2 / All</summary>
    public string EducationLevels { get; set; } = "All";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? LogoPath { get; set; }
    public string? PrincipalName { get; set; }
    public bool IsActive { get; set; } = true;

    // ---------- Phase 3: پروفایل جامع مدرسه ----------
    /// <summary>نام نمایشی (در سربرگ‌ها و اسناد).</summary>
    public string? DisplayName { get; set; }
    /// <summary>کد مدرسه (وزارت آموزش و پرورش).</summary>
    public string? SchoolCode { get; set; }
    /// <summary>تصویر سربرگ اسناد رسمی.</summary>
    public string? HeaderImagePath { get; set; }
    /// <summary>جنسیت پذیرش (Mixed/Boys/Girls).</summary>
    public SchoolAdmissionGender AdmissionGender { get; set; } = SchoolAdmissionGender.Mixed;
    public string? Province { get; set; }
    public string? City { get; set; }
    /// <summary>منطقه آموزشی.</summary>
    public string? EducationRegion { get; set; }
    public string? PostalCode { get; set; }
    /// <summary>شماره تماس دوم.</summary>
    public string? Phone2 { get; set; }
    public string? Website { get; set; }
    /// <summary>نام معاونان (متن آزاد با جداکننده).</summary>
    public string? DeputyNames { get; set; }
    /// <summary>شیفت کاری مدرسه.</summary>
    public SchoolShift Shift { get; set; } = SchoolShift.Morning;
    /// <summary>روزهای کاری (CSV: Sat,Sun,Mon,Tue,Wed,Thu).</summary>
    public string WorkDaysCsv { get; set; } = "Sat,Sun,Mon,Tue,Wed";
    /// <summary>شروع فعالیت روزانه.</summary>
    public TimeSpan? ActivityStartTime { get; set; }
    /// <summary>پایان فعالیت روزانه.</summary>
    public TimeSpan? ActivityEndTime { get; set; }
    /// <summary>ظرفیت کل مدرسه (تعداد دانش‌آموز).</summary>
    public int? Capacity { get; set; }
    /// <summary>
    /// تنظیمات جزئی‌تر به‌صورت JSON ساخت‌یافته: آموزشی/ظاهری/چاپ/ارتباطات/کلاس مجازی.
    /// فیلدهای پرجستجو ستون مستقل هستند؛ این blob برای تنظیمات کم‌استفاده است.
    /// </summary>
    public string? SettingsJson { get; set; }

    /// <summary>واحد پول نمایشی (مثلاً «ریال»).</summary>
    public string Currency { get; set; } = "ریال";
    /// <summary>منطقه زمانی تجاری مدرسه.</summary>
    public string TimeZoneId { get; set; } = "Asia/Tehran";
}