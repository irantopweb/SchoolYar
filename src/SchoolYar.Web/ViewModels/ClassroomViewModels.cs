using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace SchoolYar.Web.ViewModels;

public class ClassroomRow
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int GradeLevel { get; set; }
    public int Capacity { get; set; }
    public int StudentCount { get; set; }
    public string? TeacherName { get; set; }
    public string YearTitle { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public class ClassroomFormViewModel
{
    [Required(ErrorMessage = "نام کلاس الزامی است.")]
    [Display(Name = "نام کلاس (مثلاً هفتم الف)")]
    public string Name { get; set; } = string.Empty;

    [Range(1, 12, ErrorMessage = "پایه باید بین ۱ تا ۱۲ باشد.")]
    [Display(Name = "پایه تحصیلی")]
    public int GradeLevel { get; set; } = 7;

    [Range(1, 100, ErrorMessage = "ظرفیت معتبر نیست.")]
    [Display(Name = "ظرفیت")]
    public int Capacity { get; set; } = 30;

    [Required(ErrorMessage = "سال تحصیلی الزامی است.")]
    [Display(Name = "سال تحصیلی")]
    public Guid AcademicYearId { get; set; }

    [Display(Name = "آموزش‌دهنده مسئول")]
    public Guid? TeacherUserId { get; set; }

    public Guid? Id { get; set; }

    public List<SelectListItem> YearOptions { get; set; } = [];
    public List<SelectListItem> TeacherOptions { get; set; } = [];
}