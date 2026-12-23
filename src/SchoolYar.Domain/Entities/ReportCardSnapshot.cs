using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>وضعیت نسخهٔ کارنامهٔ نهایی‌شده (OR-06 TASK 07).</summary>
public enum ReportCardSnapshotStatus
{
    /// <summary>نسخهٔ معتبر و نهایی فعلی</summary>
    Final = 0,
    /// <summary>نسخهٔ قبلی که با صدور نسخهٔ جدید بایگانی شده (تاریخی)</summary>
    Superseded = 1,
}

/// <summary>
/// اسنپ‌شات کارنامهٔ رسمی نهایی‌شده: نمرات، ضرایب، معدل، رتبه و سیاست محاسبه در زمان صدور
/// ذخیره می‌شوند تا تغییر ضریب یا سیاست جاری، کارنامهٔ صادرشدهٔ قبلی را تغییر ندهد.
/// </summary>
public class ReportCardSnapshot : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StudentId { get; set; }

    public Guid? AcademicYearId { get; set; }
    public string AcademicYearTitle { get; set; } = string.Empty;

    public string StudentName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public string? ClassName { get; set; }
    public int GradeLevel { get; set; }

    /// <summary>شمارهٔ نسخه (از ۱؛ با هر اصلاح/صدور مجدد یکی بیشتر می‌شود).</summary>
    public int Version { get; set; } = 1;
    public ReportCardSnapshotStatus Status { get; set; } = ReportCardSnapshotStatus.Final;

    /// <summary>معدل ساده از ۲۰ — null یعنی محاسبه نشده.</summary>
    public decimal? Gpa { get; set; }
    /// <summary>معدل وزنی از ۲۰ بر اساس ضریب هر درس — null یعنی محاسبه نشده.</summary>
    public decimal? WeightedGpa { get; set; }
    public int? Rank { get; set; }
    public int ClassSize { get; set; }

    /// <summary>ردیف‌های دروس در زمان صدور (JSON: Subject, Average, Coefficient, ExamCount, Description, Passed).</summary>
    public string PayloadJson { get; set; } = "[]";
    /// <summary>شرح سیاست محاسبه در زمان صدور (برای شفافیت تاریخی).</summary>
    public string? PolicyNoteFa { get; set; }

    public string? IssuedByUserId { get; set; }
    public string? IssuedByNameFa { get; set; }
    public DateTime IssuedAtUtc { get; set; }

    /// <summary>دلیل اصلاح یا صدور مجدد (برای نسخه‌های بعدی اجباری است).</summary>
    public string? CorrectionReasonFa { get; set; }
    /// <summary>نسخه‌ای که این نسخه جایگزین آن شده است.</summary>
    public Guid? SupersedesSnapshotId { get; set; }
}

/// <summary>قواعد خالص نسخه‌بندی کارنامهٔ رسمی (قابل آزمون).</summary>
public static class ReportCardSnapshotRules
{
    /// <summary>شمارهٔ نسخهٔ بعدی برای یک دانش‌آموز.</summary>
    public static int NextVersion(IEnumerable<ReportCardSnapshot> existing)
        => existing.Any() ? existing.Max(x => x.Version) + 1 : 1;

    /// <summary>آیا برای صدور/اصلاح مجدد، ثبت دلیل الزامی است؟ (وقتی نسخهٔ نهایی قبلی وجود دارد)</summary>
    public static bool RequiresReason(IEnumerable<ReportCardSnapshot> existing)
        => existing.Any(x => x.Status == ReportCardSnapshotStatus.Final);

    public static string StatusFa(ReportCardSnapshotStatus status) => status switch
    {
        ReportCardSnapshotStatus.Superseded => "بایگانی‌شده (نسخهٔ قبلی)",
        _ => "نهایی",
    };

    /// <summary>برچسب فارسی نسخه برای نمایش (تاریخی/جاری).</summary>
    public static string VersionFa(ReportCardSnapshot s) => $"نسخهٔ {s.Version} — {StatusFa(s.Status)}";
}

/// <summary>ردیف دروس ذخیره‌شده در اسنپ‌شات (JSON).</summary>
public sealed record ReportCardSnapshotRow(
    string Subject,
    decimal Average,
    decimal Coefficient,
    int ExamCount,
    string Description,
    bool Passed);
