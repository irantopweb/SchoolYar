namespace SchoolYar.Web.ViewModels;

/// <summary>فرزندِ متصل به والد (نمای فهرست پنل والدین).</summary>
public class ParentChildRow
{
    public Guid StudentId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public string? ClassName { get; set; }
    public string RelationshipFa { get; set; } = string.Empty;
}

public class ParentGradeRow
{
    public string Subject { get; set; } = string.Empty;
    public string ExamTitle { get; set; } = string.Empty;
    public decimal Score { get; set; }
    public decimal MaxScore { get; set; }
    /// <summary>برچسب سال تحصیلی نمره (OR-04 TASK 06 باقی‌مانده) — مثلاً «۱۴۰۴-۱۴۰۵».</summary>
    public string? YearFa { get; set; }
    /// <summary>برچسب نوبت/ترم از نوع ارزشیابی — مثلاً «نوبت اول».</summary>
    public string? TermFa { get; set; }
}

public class ParentScheduleRow
{
    public int Day { get; set; }
    public int Period { get; set; }
    public string Subject { get; set; } = string.Empty;
    /// <summary>OR-06.1 TASK 02: ساعت واقعی و وضعیت زنگ از الگوی مؤثر مدرسه.</summary>
    public string StartFa { get; set; } = string.Empty;
    public string EndFa { get; set; } = string.Empty;
    public string StatusFa { get; set; } = string.Empty;
    public string StatusClass { get; set; } = "status-info";
}

/// <summary>جزئیات یک فرزند در پنل والدین (تجمیع از نمرات/حضور/مالی/برنامه).</summary>
public class ParentChildDetailViewModel
{
    public Guid StudentId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public string? ClassName { get; set; }
    /// <summary>معدل ساده از ۲۰ — null یعنی «محاسبه نشده» (فقدان نمرهٔ منتشرشده)، نه صفر (OR-05 TASK A04).</summary>
    public decimal? AverageScore { get; set; }
    /// <summary>معدل وزنی بر اساس ضریب درس‌ها — null یعنی محاسبه نشده (OR-05 TASK A04/A05).</summary>
    public decimal? WeightedAverageScore { get; set; }
    /// <summary>علت محاسبه‌نشدن معدل (فقدان نمره / نمرات منتشرنشده / سال دیگر) — OR-05 TASK A04.</summary>
    public string? GpaReasonFa { get; set; }
    public int PresentCount { get; set; }
    public int AbsentCount { get; set; }
    public int LateCount { get; set; }
    public int UnpaidInstallments { get; set; }
    public List<ParentGradeRow> Grades { get; set; } = [];
    public List<ParentScheduleRow> Schedule { get; set; } = [];
}

/// <summary>سطر رستری کلاس (دانش‌آموز + معدل تقریبی).</summary>
public class RosterRow
{
    public Guid StudentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public decimal Average { get; set; }
}

/// <summary>کلاسِ پنل معلم؛ زنگ‌ها بر اساس کلید اسکالر ClassroomId گروه می‌شوند
/// (Distinct روی موجودیت‌های EF بدون tracking به‌خاطر تساوی مرجعی کار نمی‌کند).</summary>
public class PortalClassGroup
{
    public Guid ClassroomId { get; set; }
    public string ClassName { get; set; } = string.Empty;
    public List<string> SubjectNames { get; set; } = [];
    public int SlotCount { get; set; }
}

/// <summary>مدل پنل معلم: فهرست کلاس‌های یکتا + برنامه هفتگی تدریس.</summary>
public class PortalIndexViewModel
{
    public List<PortalClassGroup> Classes { get; set; } = [];
    public List<SchoolYar.Domain.Entities.ScheduleSlot> Slots { get; set; } = [];
}