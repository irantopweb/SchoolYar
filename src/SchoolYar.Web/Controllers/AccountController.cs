using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Identity;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

public class AccountController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    SchoolYarDbContext db,
    IAuditService auditService) : Controller
{
    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Dashboard");
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var user = await userManager.FindByNameAsync(model.UserName);
        if (user is null || !user.IsActiveAccount)
        {
            ModelState.AddModelError(string.Empty, "نام کاربری یا رمز عبور نادرست است، یا حساب غیرفعال شده است.");
            return View(model);
        }

        var result = await signInManager.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "حساب کاربری موقتاً به دلیل تلاش‌های ناموفق متعدد قفل شده است. بعد از ۱۰ دقیقه دوباره تلاش کنید.");
            return View(model);
        }
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "نام کاربری یا رمز عبور نادرست است.");
            return View(model);
        }

        await auditService.LogAsync(nameof(ApplicationUser), user.Id.ToString(), AuditAction.Login,
            summaryFa: "ورود به سامانه", schoolId: null);

        // محافظت در برابر Open Redirect (بند 07.09)
        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return Redirect(model.ReturnUrl);
        var portalRoles = await db.UserSchoolRoles.IgnoreQueryFilters()
            .Where(r => r.UserId == user.Id && r.IsActive)
            .Select(r => r.Role).Distinct().ToListAsync();
        if (portalRoles.Contains(SchoolYar.Domain.Security.AppRoles.Student))
            return RedirectToAction("Index", "StudentPortal");
        if (portalRoles.Contains(SchoolYar.Domain.Security.AppRoles.Parent))
            return RedirectToAction("Index", "ParentPortal");
        // Phase 3.2.1 §3: معلم مستقیماً به پرتال تدریس خود هدایت شود (نه داشبورد اداری)
        if (portalRoles.Contains(SchoolYar.Domain.Security.AppRoles.Teacher))
            return RedirectToAction("Index", "TeacherPortal");
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is not null)
            await auditService.LogAsync(nameof(ApplicationUser), user.Id.ToString(), AuditAction.Logout,
                summaryFa: "خروج از سامانه");
        await signInManager.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> AccessDenied()
    {
        await Task.CompletedTask;
        return View();
    }

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Profile()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return RedirectToAction(nameof(Login));
        return View(new ProfileViewModel
        {
            FirstName = user.FirstName,
            LastName = user.LastName,
            Email = user.Email,
            PhoneNumber = user.PhoneNumber,
            UserName = user.UserName,
            ThemePreference = user.ThemePreference,
        });
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(ProfileViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await userManager.GetUserAsync(User);
        if (user is null) return RedirectToAction(nameof(Login));

        var old = new { user.FirstName, user.LastName, user.Email, user.PhoneNumber };
        user.FirstName = model.FirstName.Trim();
        user.LastName = model.LastName.Trim();
        user.Email = model.Email?.Trim();
        user.PhoneNumber = model.PhoneNumber?.Trim();
        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        await auditService.LogAsync(nameof(ApplicationUser), user.Id.ToString(), AuditAction.Update,
            AuditService.Diff(old, new { user.FirstName, user.LastName, user.Email, user.PhoneNumber }),
            summaryFa: "پروفایل کاربری به‌روزرسانی شد.");
        TempData["Success"] = "اطلاعات پروفایل با موفقیت ذخیره شد.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpGet]
    [Authorize]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await userManager.GetUserAsync(User);
        if (user is null) return RedirectToAction(nameof(Login));

        var result = await userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        await auditService.LogAsync(nameof(ApplicationUser), user.Id.ToString(), AuditAction.PasswordChange,
            summaryFa: "رمز عبور تغییر کرد."); // بدون ذخیره مقدار رمز (بند 13.10)
        TempData["Success"] = "رمز عبور با موفقیت تغییر کرد.";
        return RedirectToAction(nameof(Profile));
    }

    /// <summary>تغییر نقش فعال برای کاربران چندنقش (بند 05.05/05.06).</summary>
    /// <summary>فهرست نقش‌های کاربر برای پنل پروفایل (بند 05.05).</summary>
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> MyRoles()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Json(new { roles = Array.Empty<object>() });

        var roles = await db.UserSchoolRoles
            .IgnoreQueryFilters()
            .Where(r => r.UserId == user.Id && r.IsActive)
            .Select(r => new { r.Id, Role = r.Role, SchoolId = r.SchoolId })
            .ToListAsync();

        return Json(new
        {
            roles = roles.Select(r => new
            {
                id = r.Id,
                roleFa = AppRoles.ToFa(r.Role),
                isActive = string.Equals(user.ActiveRole, r.Role, StringComparison.Ordinal),
            }),
        });
    }

    /// <summary>ذخیره ترجیح تم کاربر (بند 06.10).</summary>
    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveTheme(string theme)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return NotFound();
        if (theme is not ("light" or "dark")) return BadRequest();
        user.ThemePreference = theme;
        await userManager.UpdateAsync(user);
        return Ok();
    }

    /// <summary>تغییر نقش فعال برای کاربران چندنقش (بند 05.05/05.06).</summary>
    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SwitchRole(Guid userSchoolRoleId)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return RedirectToAction(nameof(Login));

        var assignment = await db.UserSchoolRoles
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.Id == userSchoolRoleId && r.UserId == user.Id && r.IsActive);
        if (assignment is null)
        {
            TempData["Error"] = "نقش انتخاب‌شده در دسترس نیست.";
            return RedirectToAction(nameof(Profile));
        }

        var previousRole = user.ActiveRole;
        user.ActiveRole = assignment.Role;
        await userManager.UpdateAsync(user);
        await signInManager.RefreshSignInAsync(user);
        await auditService.LogAsync(nameof(ApplicationUser), user.Id.ToString(), AuditAction.RoleChange,
            [new AuditFieldChange("نقش فعال",
                string.IsNullOrEmpty(previousRole) ? "—" : AppRoles.ToFa(previousRole),
                AppRoles.ToFa(assignment.Role))],
            summaryFa: $"نقش فعال به «{AppRoles.ToFa(assignment.Role)}» تغییر کرد.");
        return RedirectToAction("Index", "Dashboard");
    }
}