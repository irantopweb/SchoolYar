using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Web.ViewModels;

// ===================== ثبت حضور (Mark) =====================
public class AttendanceMarkViewModel
{
    public Guid? ClassroomId { get; set; }
    /// <summary>تاریخ انتخاب‌شده به‌صورت رشته شمسی (YYYY/MM/DD).</summary>
    public string DateJalali { get; set; } = string.Empty;
    public List<SelectListItem> ClassroomOptions { get; set; } = [];
    public List<AttendanceRowViewModel> Rows { get; set; } = [];
    /// <summary>OR-06.1 TASK 04: زنگ/جلسهٔ انتخاب‌شده؛ null یعنی «حضور روزانه».</summary>
    public int? PeriodIndex { get; set; }
    public List<SelectListItem> PeriodOptions { get; set; } = [];
    /// <summary>یادداشت/هشدار حالت جلسه (مثلاً تعطیل یا زمان‌بندی‌نشده).</summary>
    public string? LessonNoteFa { get; set; }
    public bool LessonBlocked { get; set; }
    public bool IsLessonMode => PeriodIndex.HasValue;
    public bool AlreadyMarked { get; set; }
    public int PresentCount { get; set; }
    public int LateCount { get; set; }
    public int AbsentCount { get; set; }
    public int ExcusedCount { get; set; }
    /// <summary>تعداد دانش‌آموزانی که هنوز وضعیتشان ثبت نشده (نه صفر، نه حاضر).</summary>
    public int UnrecordedCount { get; set; }
    /// <summary>درصد پوشش ثبت حضور در این کلاس/روز.</summary>
    public double CoveragePercent => Rows.Count > 0 ? Math.Round(Rows.Count(r => r.HasRecord) * 100.0 / Rows.Count, 1) : 0;
}

public class AttendanceRowViewModel
{
    public Guid StudentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    /// <summary>وضعیت ثبت‌شده؛ null یعنی «ثبت نشده» (نه حاضرِ پیش‌فرض).</summary>
    public AttendanceStatus? Status { get; set; }
    public string? Note { get; set; }
    public bool HasRecord { get; set; }

    /// <summary>تصویر دانش‌آموز برای حضور و غیاب سریع (Phase 3.2 §5).</summary>
    public string PhotoUrl => $"/Files/Photo?ownerType=Student&ownerId={StudentId}&thumb=true";
}

/// <summary>فرم POST ثبت دسته‌جمعی حضور.</summary>
public class MarkAttendanceForm
{
    public Guid ClassroomId { get; set; }
    /// <summary>تاریخ شمسی روز (YYYY/MM/DD).</summary>
    [Required(ErrorMessage = "تاریخ الزامی است.")]
    public string Date { get; set; } = string.Empty;
    /// <summary>OR-06.1 TASK 04: اگر مقدار داشته باشد، حضور «همان جلسه/زنگ» ثبت می‌شود.</summary>
    public int? PeriodIndex { get; set; }
    public List<AttendanceEntryInput> Entries { get; set; } = [];
}

public class AttendanceEntryInput
{
    public Guid StudentId { get; set; }
    /// <summary>وضعیت؛ null/خالی یعنی «ثبت نشده» — رکوردی برای این دانش‌آموز ساخته نمی‌شود.</summary>
    public AttendanceStatus? Status { get; set; }
    public string? Note { get; set; }
}

// ===================== گزارش ماهانه =====================
public class AttendanceReportViewModel
{
    public Guid? ClassroomId { get; set; }
    public string FromJalali { get; set; } = string.Empty;
    public string ToJalali { get; set; } = string.Empty;
    public List<SelectListItem> ClassroomOptions { get; set; } = [];
    public List<AttendanceReportRow> Rows { get; set; } = [];
    public double OverallRate { get; set; }
    public int TotalStudents { get; set; }
    /// <summary>OR-06 TASK 05: پوشش ثبت حضور هر کلاس در روز گزارش (کلاس‌های ثبت‌نشده).</summary>
    public List<ClassCoverageRow> ClassCoverage { get; set; } = [];
}

/// <summary>پوشش ثبت حضور یک کلاس در روز انتخاب‌شدهٔ گزارش.</summary>
public sealed class ClassCoverageRow
{
    public Guid ClassroomId { get; set; }
    public string ClassroomName { get; set; } = string.Empty;
    public int ActiveStudents { get; set; }
    public int RecordedStudents { get; set; }
    public int UnrecordedStudents { get; set; }
    public double CoveragePercent { get; set; }
}

public class AttendanceReportRow
{
    public Guid StudentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public int PresentCount { get; set; }
    public int LateCount { get; set; }
    public int AbsentCount { get; set; }
    public int ExcusedCount { get; set; }
    public int RecordedDays { get; set; }
    public double Rate { get; set; }
}