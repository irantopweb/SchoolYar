using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace SchoolYar.Web.ViewModels;

public class UserFormViewModel
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "نام الزامی است.")]
    [Display(Name = "نام")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام خانوادگی الزامی است.")]
    [Display(Name = "نام خانوادگی")]
    public string LastName { get; set; } = string.Empty;

    // نام کاربری و نقش در کنترلر (فقط هنگام ایجاد) اعتبارسنجی می‌شوند؛ در ویرایش ثابت هستند.
    [Display(Name = "نام کاربری")]
    public string UserName { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "ایمیل معتبر نیست.")]
    [Display(Name = "ایمیل")]
    public string? Email { get; set; }

    [Display(Name = "تلفن همراه")]
    public string? PhoneNumber { get; set; }

    [Display(Name = "کد ملی")]
    public string? NationalId { get; set; }

    [Display(Name = "نقش")]
    public string Role { get; set; } = string.Empty;

    [Display(Name = "رمز عبور موقت")]
    public string? Password { get; set; }

    [Display(Name = "حساب فعال است")]
    public bool IsActiveAccount { get; set; } = true;

    public List<SelectListItem> RoleOptions { get; set; } = [];
}