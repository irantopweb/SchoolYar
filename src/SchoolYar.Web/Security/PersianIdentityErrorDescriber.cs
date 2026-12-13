using Microsoft.AspNetCore.Identity;

namespace SchoolYar.Web.Security;

/// <summary>پیام‌های خطای Identity به فارسی روان (بند 09.13).</summary>
public class PersianIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DefaultError() => new() { Code = nameof(DefaultError), Description = "یک خطای ناشناخته رخ داد. لطفاً دوباره تلاش کنید." };
    public override IdentityError PasswordMismatch() => new() { Code = nameof(PasswordMismatch), Description = "رمز عبور وارد‌شده نادرست است." };
    public override IdentityError InvalidUserName(string? userName) => new() { Code = nameof(InvalidUserName), Description = $"نام کاربری «{userName}» معتبر نیست. فقط حروف، اعداد، نقطه و خط‌تیره مجاز است." };
    public override IdentityError DuplicateUserName(string userName) => new() { Code = nameof(DuplicateUserName), Description = $"نام کاربری «{userName}» قبلاً ثبت شده است." };
    public override IdentityError InvalidEmail(string? email) => new() { Code = nameof(InvalidEmail), Description = $"ایمیل «{email}» معتبر نیست." };
    public override IdentityError DuplicateEmail(string email) => new() { Code = nameof(DuplicateEmail), Description = $"ایمیل «{email}» قبلاً ثبت شده است." };
    public override IdentityError PasswordTooShort(int length) => new() { Code = nameof(PasswordTooShort), Description = $"رمز عبور باید حداقل {length} کاراکتر باشد." };
    public override IdentityError PasswordRequiresNonAlphanumeric() => new() { Code = nameof(PasswordRequiresNonAlphanumeric), Description = "رمز عبور باید حداقل یک کاراکتر غیرعددی (!@#$%…) داشته باشد." };
    public override IdentityError PasswordRequiresDigit() => new() { Code = nameof(PasswordRequiresDigit), Description = "رمز عبور باید حداقل یک رقم (0-9) داشته باشد." };
    public override IdentityError PasswordRequiresUpper() => new() { Code = nameof(PasswordRequiresUpper), Description = "رمز عبور باید حداقل یک حرف بزرگ داشته باشد." };
    public override IdentityError UserAlreadyHasPassword() => new() { Code = nameof(UserAlreadyHasPassword), Description = "این کاربر قبلاً رمز عبور دارد." };
    public override IdentityError UserLockoutNotEnabled() => new() { Code = nameof(UserLockoutNotEnabled), Description = "قفل حساب برای این کاربر فعال نیست." };
    public override IdentityError UserAlreadyInRole(string role) => new() { Code = nameof(UserAlreadyInRole), Description = $"کاربر در نقش «{role}» است." };
    public override IdentityError UserNotInRole(string role) => new() { Code = nameof(UserNotInRole), Description = $"کاربر در نقش «{role}» نیست." };
    public override IdentityError InvalidToken() => new() { Code = nameof(InvalidToken), Description = "لینک یا کد استفاده‌شده نامعتبر یا منقضی است." };
    public override IdentityError PasswordRequiresUniqueChars(int sharedCharacters) => new() { Code = nameof(PasswordRequiresUniqueChars), Description = $"رمز عبور باید حداقل {sharedCharacters} کاراکتر یکتا داشته باشد." };
}