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
    public bool AlreadyMarked { get; set; }
    public int PresentCount { get; set; }
    public int LateCount { get; set; }
    public int AbsentCount { get; set; }
    public int ExcusedCount { get; set; }
}

public class AttendanceRowViewModel
{
    public Guid StudentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public AttendanceStatus Status { get; set; } = AttendanceStatus.Present;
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
    public List<AttendanceEntryInput> Entries { get; set; } = [];
}

public class AttendanceEntryInput
{
    public Guid StudentId { get; set; }
    public AttendanceStatus Status { get; set; } = AttendanceStatus.Present;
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