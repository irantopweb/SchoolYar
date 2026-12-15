using System.ComponentModel.DataAnnotations;

namespace SchoolYar.Web.ViewModels;

public class AcademicYearRow
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string StartJalali { get; set; } = string.Empty;
    public string EndJalali { get; set; } = string.Empty;
    public bool IsCurrent { get; set; }
    public int ClassroomCount { get; set; }
}

public class AcademicYearFormViewModel
{
    [Required(ErrorMessage = "عنوان الزامی است.")]
    [Display(Name = "عنوان (مثلاً ۱۴۰۴-۱۴۰۵)")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "تاریخ شروع الزامی است.")]
    [Display(Name = "تاریخ شروع (شمسی)")]
    public string StartDateJalali { get; set; } = string.Empty;

    [Required(ErrorMessage = "تاریخ پایان الزامی است.")]
    [Display(Name = "تاریخ پایان (شمسی)")]
    public string EndDateJalali { get; set; } = string.Empty;

    public Guid? Id { get; set; }

    [Display(Name = "سال تحصیلی فعال است")]
    public bool IsCurrent { get; set; }
}