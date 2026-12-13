using System.ComponentModel.DataAnnotations;

namespace SchoolYar.Web.ViewModels;

public class GuardianListRow
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Mobile { get; set; } = string.Empty;
    public string? Occupation { get; set; }
    public int StudentsCount { get; set; }
    public bool IsActive { get; set; }
}

public class GuardianFormViewModel
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "نام الزامی است.")]
    [Display(Name = "نام")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام خانوادگی الزامی است.")]
    [Display(Name = "نام خانوادگی")]
    public string LastName { get; set; } = string.Empty;

    [RegularExpression(@"^\d{10}$", ErrorMessage = "کد ملی باید ۱۰ رقم باشد.")]
    [Display(Name = "کد ملی")]
    public string? NationalId { get; set; }

    [Required(ErrorMessage = "موبایل الزامی است.")]
    [RegularExpression(@"^09\d{9}$", ErrorMessage = "شماره همراه معتبر نیست. مثال: 09121234567")]
    [Display(Name = "موبایل")]
    public string Mobile { get; set; } = string.Empty;

    [Display(Name = "شغل")]
    public string? Occupation { get; set; }

    [Display(Name = "آدرس")]
    public string? Address { get; set; }

    [EmailAddress(ErrorMessage = "ایمیل معتبر نیست.")]
    [Display(Name = "ایمیل")]
    public string? Email { get; set; }

    [Display(Name = "فعال")]
    public bool IsActive { get; set; } = true;
}