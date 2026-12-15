using System.ComponentModel.DataAnnotations;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Web.ViewModels;

public class StaffListRow
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string PositionFa { get; set; } = string.Empty;
    public string Mobile { get; set; } = string.Empty;
    public string HireDateJalali { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public class StaffFormViewModel
{
    [Required(ErrorMessage = "نام الزامی است.")]
    [Display(Name = "نام")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام خانوادگی الزامی است.")]
    [Display(Name = "نام خانوادگی")]
    public string LastName { get; set; } = string.Empty;

    [RegularExpression(@"^\d{10}$", ErrorMessage = "کد ملی باید ۱۰ رقم باشد.")]
    [Display(Name = "کد ملی")]
    public string? NationalId { get; set; }

    [Display(Name = "سمت")]
    public StaffPosition Position { get; set; } = StaffPosition.Teacher;

    [Required(ErrorMessage = "موبایل الزامی است.")]
    [RegularExpression(@"^09\d{9}$", ErrorMessage = "شماره همراه معتبر نیست.")]
    [Display(Name = "موبایل")]
    public string Mobile { get; set; } = string.Empty;

    [Display(Name = "تاریخ شروع به کار (شمسی)")]
    public string? HireDateJalali { get; set; }

    public Guid? Id { get; set; }

    [Display(Name = "فعال")]
    public bool IsActive { get; set; } = true;
}