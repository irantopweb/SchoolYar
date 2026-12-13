using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Web.ViewModels;

public class StudentListRow
{
    public Guid Id { get; set; }
    public string FileNumber { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? NationalId { get; set; }
    public string BirthDateJalali { get; set; } = string.Empty;
    public string GenderFa { get; set; } = string.Empty;
    public string StatusFa { get; set; } = string.Empty;
    public string? ClassName { get; set; }
}

public class StudentFormViewModel
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "شماره پرونده الزامی است.")]
    [StringLength(30)]
    [Display(Name = "شماره پرونده")]
    public string FileNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام الزامی است.")]
    [StringLength(100)]
    [Display(Name = "نام")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام خانوادگی الزامی است.")]
    [StringLength(100)]
    [Display(Name = "نام خانوادگی")]
    public string LastName { get; set; } = string.Empty;

    [RegularExpression(@"^\d{10}$", ErrorMessage = "کد ملی باید ۱۰ رقم باشد.")]
    [Display(Name = "کد ملی")]
    public string? NationalId { get; set; }

    [Required(ErrorMessage = "تاریخ تولد الزامی است.")]
    [Display(Name = "تاریخ تولد (شمسی)")]
    public string BirthDateJalali { get; set; } = string.Empty;

    [Required(ErrorMessage = "جنسیت را انتخاب کنید.")]
    [Display(Name = "جنسیت")]
    public Gender Gender { get; set; }

    [Display(Name = "محل تولد")]
    [StringLength(100)]
    public string? BirthPlace { get; set; }

    [Display(Name = "آدرس")]
    [StringLength(500)]
    public string? Address { get; set; }

    [Display(Name = "سال تحصیلی")]
    public Guid? AcademicYearId { get; set; }

    [Display(Name = "کلاس")]
    public Guid? ClassroomId { get; set; }

    [Required(ErrorMessage = "وضعیت الزامی است.")]
    [Display(Name = "وضعیت")]
    public StudentStatus Status { get; set; } = StudentStatus.Pending;

    public List<SelectListItem> YearOptions { get; set; } = [];
    public List<SelectListItem> ClassroomOptions { get; set; } = [];
    public List<SelectListItem> StatusOptions { get; set; } = [];

    /// <summary>توکن هم‌زمانی برای کنترل تعارض ویرایش (بند 03.09).</summary>
    public string? RowVersionToken { get; set; }
}

public class StudentDetailViewModel
{
    public required Student Student { get; init; }
    public required List<(Guardian Guardian, GuardianRelationship Relationship, bool IsPrimary)> Guardians { get; init; }
    public required List<AuditLog> AuditHistory { get; init; }
    public string RowVersionToken { get; set; } = string.Empty;
}