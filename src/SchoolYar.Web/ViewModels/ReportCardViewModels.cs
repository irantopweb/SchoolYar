using SchoolYar.Domain.Entities;

namespace SchoolYar.Web.ViewModels;

/// <summary>ردیف فهرست انتخاب دانش‌آموز برای مشاهده کارنامه.</summary>
public class ReportCardIndexRow
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public string? ClassName { get; set; }
}

/// <summary>مدل کارنامه قابل چاپ یک دانش‌آموز.</summary>
public class ReportCardViewModel
{
    public Guid StudentId { get; set; }
    public Guid? YearId { get; set; }

    // سربرگ
    public string SchoolName { get; set; } = string.Empty;
    public string? PrincipalName { get; set; }
    public string YearTitle { get; set; } = string.Empty;

    // مشخصات دانش‌آموز
    public string StudentName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public string? ClassName { get; set; }
    public int GradeLevel { get; set; }

    // نتایج
    public List<SubjectReport> Subjects { get; set; } = [];
    /// <summary>معدل کل از ۲۰ — null یعنی محاسبه نشده (فقدان نمرهٔ معتبر)، نه صفر.</summary>
    public double? Gpa { get; set; }
    /// <summary>معدل کل وزنی بر اساس ضریب درس‌ها (OR-05 TASK A04/A05) — null یعنی محاسبه نشده.</summary>
    public double? WeightedGpa { get; set; }
    /// <summary>ضریب هر درس بر اساس نام (OR-05 TASK A05) — منبع واحد با PDF و معدل وزنی.</summary>
    public IReadOnlyDictionary<string, decimal> SubjectCoefficients { get; set; } = new Dictionary<string, decimal>();
    /// <summary>رتبه در کلاس — null یعنی محاسبه نشده (فقدان نمرهٔ معتبر).</summary>
    public int? Rank { get; set; }
    public int ClassSize { get; set; }
    public bool OverallPassed { get; set; }
    /// <summary>آیا نمرهٔ معتبری وجود دارد؟ (بنیاد نمایش معدل/رتبه).</summary>
    public bool HasValidScores => Subjects.Count > 0;
    /// <summary>توضیح شفاف دربارهٔ فقدان نمره یا بستر سال تحصیلی.</summary>
    public string? ReasonFa { get; set; }
}

/// <summary>نمایش یک نسخهٔ نهایی‌شدهٔ کارنامه (OR-06 TASK 07).</summary>
public class ReportCardSnapshotViewModel
{
    public ReportCardSnapshot Snapshot { get; set; } = null!;
    public List<ReportCardSnapshotRow> Rows { get; set; } = [];
    public string SchoolName { get; set; } = string.Empty;
    public string? PrincipalName { get; set; }
    public List<ReportCardSnapshot> Versions { get; set; } = [];
}