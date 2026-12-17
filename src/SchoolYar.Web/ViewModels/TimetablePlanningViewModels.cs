using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Web.ViewModels;

// ===================== مأموریت هوشمند برنامه‌ریزی =====================

/// <summary>ردیف فهرست برنامه‌های هوشمند (صفحهٔ مرکز برنامه‌ریزی).</summary>
public class TimetablePlanRow
{
    public Guid Id { get; set; }
    public Guid GroupId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ProfileNameFa { get; set; } = string.Empty;
    public TimetablePlanStatus Status { get; set; }
    public string StatusFa => TimetablePlanRules.StatusFa(Status);
    public string YearTitle { get; set; } = string.Empty;
    public double? ObjectiveValue { get; set; }
    public double? FirstSolutionAtSeconds { get; set; }
    public double? SolveDurationSeconds { get; set; }
    public int EntryCount { get; set; }
    public string? FailureReasonFa { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
}

/// <summary>مدل صفحهٔ مرکز برنامه‌ریزی: فهرست گروه‌های تولید + سال تحصیلی انتخابی.</summary>
public class PlanningCenterViewModel
{
    public List<TimetablePlanRow> Plans { get; set; } = [];
    public Guid? SelectedYearId { get; set; }
    public List<SelectListItem> YearOptions { get; set; } = [];
    /// <summary>خلاصهٔ ورودی‌ها برای بنر آماده‌بودن داده‌ها.</summary>
    public int ClassroomCount { get; set; }
    public int SubjectCount { get; set; }
    public int TeacherCount { get; set; }
    public int QualificationCount { get; set; }
    public bool DataReady => ClassroomCount > 0 && SubjectCount > 0 && TeacherCount > 0 && QualificationCount > 0;
}

/// <summary>نتیجهٔ تحلیل امکان‌پذیری (صفحهٔ تحلیل).</summary>
public class FeasibilityAnalysisViewModel
{
    public string VerdictFa { get; set; } = string.Empty;
    public List<FeasibilityIssueRow> Issues { get; set; } = [];
    public Guid YearId { get; set; }
    public string YearTitle { get; set; } = string.Empty;
}

public class FeasibilityIssueRow
{
    public bool IsError { get; set; }
    public string SeverityFa => IsError ? "مانع قطعی" : "هشدار";
    public string MessageFa { get; set; } = string.Empty;
    public string? SuggestionFa { get; set; }
    public string ImpactFa { get; set; } = string.Empty;
}

/// <summary>پیش‌نویس یک برنامه: شبکهٔ هفتگی هر کلاس + متریک‌های کیفیت.</summary>
public class TimetablePlanPreviewViewModel
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ProfileNameFa { get; set; } = string.Empty;
    public TimetablePlanStatus Status { get; set; }
    public string StatusFa => TimetablePlanRules.StatusFa(Status);
    public string YearTitle { get; set; } = string.Empty;
    public double? ObjectiveValue { get; set; }
    public double? BestBound { get; set; }
    public double? GapPercent { get; set; }
    public double? SolveDurationSeconds { get; set; }
    public double? FirstSolutionAtSeconds { get; set; }
    public int SolutionsFound { get; set; }
    public string? FailureReasonFa { get; set; }
    public List<string> SolverNotes { get; set; } = [];
    public List<SoftMetricRow> SoftBreakdown { get; set; } = [];
    public List<string> Violations { get; set; } = [];
    public DateTime? PublishedAt { get; set; }
    public int PublishedSlotCount { get; set; }

    /// <summary>شبکهٔ هفتگی: classroomId → (day → period → سلول).</summary>
    public Dictionary<Guid, Dictionary<int, List<PreviewCell>>> Grids { get; set; } = [];
    public List<SelectListItem> ClassroomOptions { get; set; } = [];
    public Guid? SelectedClassroomId { get; set; }
}

public class SoftMetricRow
{
    public string NameFa { get; set; } = string.Empty;
    public double Violation { get; set; }
    public double Weight { get; set; }
    public double Contribution { get; set; }
}

public class PreviewCell
{
    public string SubjectName { get; set; } = string.Empty;
    public string? TeacherName { get; set; }
}

/// <summary>ورودی‌های موتور: ماتریس صلاحیت معلمان×دروس + ظرفیت تدریس.</summary>
public class PlanningInputsViewModel
{
    public List<PlanningTeacherRow> Teachers { get; set; } = [];
    public List<SelectListItem> SubjectOptions { get; set; } = [];
    public Dictionary<Guid, HashSet<Guid>> Qualifications { get; set; } = []; // staffId → subjectIds
    public Dictionary<Guid, List<(int Day, int Period)>> Unavailabilities { get; set; } = [];
    public Dictionary<Guid, Dictionary<Guid, double>> Preferences { get; set; } = [];
}

public class PlanningTeacherRow
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int? MaxTeachingPeriods { get; set; }
    public int QualifiedCount { get; set; }
}

/// <summary>فرم ورودی‌ها: به‌روزرسانی صلاحیت/ظرفیت/در دسترس‌بودن/ترجیح یک معلم.</summary>
public class PlanningTeacherFormViewModel
{
    [Required]
    public Guid StaffId { get; set; }

    [Display(Name = "حداکثر زنگ تدریس در هفته")]
    [Range(0, 60, ErrorMessage = "ظرفیت تدریس باید بین ۰ تا ۶۰ زنگ باشد.")]
    public int? MaxTeachingPeriods { get; set; }

    /// <summary>درس‌های دارای صلاحیت (subjectIdهای انتخاب‌شده).</summary>
    public List<Guid> QualifiedSubjectIds { get; set; } = [];

    /// <summary>زنگ‌های غیرقابل تدریس: «day-period» مثل «2-5».</summary>
    public List<string> UnavailableSlots { get; set; } = [];

    /// <summary>ترجیحات: subjectId → وزن (۰ = حذف).</summary>
    public Dictionary<Guid, double> PreferenceWeights { get; set; } = [];
}