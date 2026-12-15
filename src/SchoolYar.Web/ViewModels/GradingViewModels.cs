using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Web.ViewModels;

// ===================== فهرست آزمون‌ها =====================
public class GradingIndexViewModel
{
    public List<ExamListRow> Exams { get; set; } = [];
    public List<SelectListItem> ClassroomOptions { get; set; } = [];
    public Guid? ClassroomId { get; set; }
    public int TotalCount { get; set; }
}

public class ExamListRow
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string ClassName { get; set; } = string.Empty;
    public string TypeFa { get; set; } = string.Empty;
    public string DateJalali { get; set; } = string.Empty;
    public decimal MaxScore { get; set; }
    public int ScoredCount { get; set; }
    public int StudentCount { get; set; }
    public double AveragePercent { get; set; }
}

// ===================== فرم ایجاد آزمون =====================
public class ExamFormViewModel
{
    public List<SelectListItem> ClassroomOptions { get; set; } = [];
    public List<SelectListItem> YearOptions { get; set; } = [];
    public List<SelectListItem> TypeOptions { get; set; } = [];

    [Required(ErrorMessage = "کلاس الزامی است.")]
    [Display(Name = "کلاس")]
    public Guid ClassroomId { get; set; }

    [Display(Name = "سال تحصیلی")]
    public Guid? AcademicYearId { get; set; }

    [Required(ErrorMessage = "عنوان آزمون الزامی است.")]
    [StringLength(200)]
    [Display(Name = "عنوان آزمون")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام درس الزامی است.")]
    [StringLength(100)]
    [Display(Name = "درس")]
    public string Subject { get; set; } = string.Empty;

    [Display(Name = "نوع ارزشیابی")]
    public ExamType Type { get; set; } = ExamType.Continuous;

    [Display(Name = "تاریخ برگزاری (شمسی)")]
    public string DateJalali { get; set; } = string.Empty;

    [Range(1, 100, ErrorMessage = "نمره کامل باید بین ۱ تا ۱۰۰ باشد.")]
    [Display(Name = "نمره کامل")]
    public decimal MaxScore { get; set; } = 20m;
}

// ===================== ثبت نمرات =====================
public class ScoreEntryViewModel
{
    public required Exam Exam { get; init; }
    public string ClassName { get; set; } = string.Empty;
    public List<ScoreEntryRow> Rows { get; set; } = [];
    public double AveragePercent { get; set; }
    public int ScoredCount { get; set; }
}

public class ScoreEntryRow
{
    public Guid StudentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public decimal? ScoreValue { get; set; }
    public string? Comment { get; set; }
}

/// <summary>فرم POST ثبت/ویرایش نمرات یک آزمون.</summary>
public class SaveScoresForm
{
    public Guid ExamId { get; set; }
    public List<ScoreEntryInput> Entries { get; set; } = [];
}

public class ScoreEntryInput
{
    public Guid StudentId { get; set; }
    public decimal? ScoreValue { get; set; }
    public string? Comment { get; set; }
}