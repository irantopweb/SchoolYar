namespace SchoolYar.Web.ViewModels;

// ===================== OR-05 فاز B: میز کار یکپارچگی ثبت‌نام و تخصیص کلاس =====================

/// <summary>دستهٔ ناسازگاری ثبت‌نام/تخصیص — از دادهٔ واقعی تشخیص داده می‌شود.</summary>
public enum IntegrityIssueKind
{
    /// <summary>ساختار سالم است</summary>
    None = 0,
    /// <summary>دانش‌آموز فعال با کلاس، بدون ثبت‌نام جاری سال</summary>
    MissingCurrentEnrollment = 1,
    /// <summary>ثبت‌نام بدون کلاس</summary>
    EnrollmentWithoutClass = 2,
    /// <summary>مغایرت سال کلاس با سال ثبت‌نام</summary>
    YearMismatch = 3,
    /// <summary>مغایرت پایه (سطر ثبت‌نام با پایهٔ کلاس)</summary>
    GradeMismatch = 4,
    /// <summary>رکوردهای تکراری ثبت‌نام جاری/فعال</summary>
    Duplicate = 5,
    /// <summary>نیازمند تصمیم مدیر (بدون پیشنهاد خودکار)</summary>
    NeedsDecision = 6,
}

/// <summary>ردیف میز کار یکپارچگی — یک دانش‌آموز با وضعیت کامل ناسازگاری/سلامتی او.</summary>
public sealed class IntegrityRow
{
    public Guid StudentId { get; set; }
    public string FileNumber { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public int Status { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public Guid? ClassroomId { get; set; }
    public string? ClassName { get; set; }
    /// <summary>سال تحصیلی کلاس تخصیص‌یافته.</summary>
    public Guid? ClassroomYearId { get; set; }
    public string? ClassroomYearTitle { get; set; }
    public int? ClassroomGrade { get; set; }
    /// <summary>سال تحصیلی مندرج در پروندهٔ دانش‌آموز (Student.AcademicYearId).</summary>
    public Guid? StudentYearId { get; set; }
    public string? StudentYearTitle { get; set; }
    /// <summary>سال هدف میز کار (انتخاب‌شده یا جاری).</summary>
    public Guid TargetYearId { get; set; }
    public string TargetYearTitle { get; set; } = string.Empty;
    public IntegrityIssueKind Issue { get; set; }
    public string IssueFa { get; set; } = string.Empty;
    /// <summary>علت دقیق ناسازگاری از دادهٔ واقعی.</summary>
    public string ReasonFa { get; set; } = string.Empty;
    /// <summary>درجه اهمیت: بالا/متوسط/پایین.</summary>
    public string SeverityFa { get; set; } = string.Empty;
    public string SeverityClass { get; set; } = string.Empty;
    /// <summary>پیشنهاد اصلاح (یا علت نیازمند تصمیم بودن).</summary>
    public string SuggestionFa { get; set; } = string.Empty;
    /// <summary>آیا این مورد با اقدام خودکار (تأیید ثبت‌نام سال جاری) قابل اصلاح است؟</summary>
    public bool AutoFixable { get; set; }
    /// <summary>تعداد سوابق ثبت‌نام موجود (همهٔ سال‌ها).</summary>
    public int EnrollmentCount { get; set; }
    /// <summary>خلاصهٔ سوابق ثبت‌نام (سال/کلاس/وضعیت) برای نمایش سریع.</summary>
    public string? EnrollmentSummaryFa { get; set; }
    /// <summary>آیا سابقهٔ «اصلاح‌شده» با نشان یکپارچگی دارد؟</summary>
    public bool PreviouslyFixed { get; set; }
}

/// <summary>ViewModel میز کار یکپارچگی (B02 + گزارش مدیریتی B05).</summary>
public class IntegrityWorkbenchViewModel
{
    public Guid? SelectedYearId { get; set; }
    /// <summary>عنوان سال هدف (جاری یا انتخاب‌شده) برای سربرگ.</summary>
    public string TargetYearTitle { get; set; } = string.Empty;
    public List<FilterOptionEx> YearOptions { get; set; } = [];
    public int? SelectedGrade { get; set; }
    public List<int> Grades { get; set; } = [];
    public Guid? SelectedClassroomId { get; set; }
    public List<FilterOptionEx> ClassroomOptions { get; set; } = [];
    public IntegrityIssueKind? SelectedIssue { get; set; }
    public string? Search { get; set; }
    public List<IntegrityRow> Rows { get; set; } = [];
    // ===== شاخص‌های گزارش مدیریتی (B05) =====
    public int ValidEnrollmentCount { get; set; }
    public int WithoutCurrentEnrollmentCount { get; set; }
    public int EnrollmentWithoutClassCount { get; set; }
    public int YearMismatchCount { get; set; }
    public int GradeMismatchCount { get; set; }
    public int DuplicateCount { get; set; }
    public int FixedCount { get; set; }
    public int NeedsDecisionCount { get; set; }
    public int TotalAssigned { get; set; }
    public bool CanFix { get; set; }
}

/// <summary>گزینهٔ فیلتر (سال یا کلاس) با وضعیت انتخاب.</summary>
public sealed class FilterOptionEx
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool Selected { get; set; }
    public int GradeLevel { get; set; }
}

/// <summary>جزئیات پروندهٔ یک مورد در ویزارد (مراحل ۱ و ۲).</summary>
public class IntegrityCaseViewModel
{
    public IntegrityRow Row { get; set; } = new();
    public int Step { get; set; } = 1;
    /// <summary>اقدام انتخاب‌شده در مرحلهٔ ۲: confirm | reassign | none</summary>
    public string Action { get; set; } = string.Empty;
    public Guid? TargetClassroomId { get; set; }
    public List<FilterOptionEx> AvailableClassrooms { get; set; } = [];
    /// <summary>پیش‌نمایش وضعیت بعد از اصلاح (متن‌های فارسی آمادهٔ نمایش).</summary>
    public List<string> PreviewLines { get; set; } = [];
    /// <summary>نتایج کنترل ظرفیت و قواعد ثبت‌نام (مرحلهٔ ۵).</summary>
    public List<string> ValidationLines { get; set; } = [];
    public bool ValidationOk { get; set; }
    /// <summary>سوابق سنوات گذشته (جدول مرحلهٔ ۲).</summary>
    public List<EnrollmentHistoryLine> History { get; set; } = [];
    public string? ErrorFa { get; set; }
}

/// <summary>یک سطر از سوابق ثبت‌نام دانش‌آموز.</summary>
public sealed class EnrollmentHistoryLine
{
    public string YearTitle { get; set; } = string.Empty;
    public string? ClassName { get; set; }
    public int? GradeLevel { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public bool IsCurrent { get; set; }
    public string EnrollmentDateJalali { get; set; } = string.Empty;
    public string? Notes { get; set; }
}