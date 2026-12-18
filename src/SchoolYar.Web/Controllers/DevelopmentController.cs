using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;

namespace SchoolYar.Web.Controllers;

/// <summary>
/// ابزار بررسی دستی نقش‌ها (Phase 3.2 §10) — فقط در محیط Development و فقط برای مدیر فنی/مدرسه.
/// ورود آزمایشی کنترل‌شده به حساب‌های نمایشیِ seed شده (بدون Backdoor، بدون رمز عمومی،
/// بدون دسترسی به حساب کاربران واقعی). در Production مسیرها کاملاً غیرفعال هستند.
/// </summary>
[Authorize]
public class DevelopmentController(
    SchoolYarDbContext db,
    UserManager<IdentityUser> userManager,
    SignInManager<IdentityUser> signInManager,
    IWebHostEnvironment env,
    IPermissionEvaluator permissions) : Controller
{
    /// <summary>حساب‌های نمایشی مجاز برای ورود آزمایشی (دادهٔ seed شدهٔ مستقل).</summary>
    private static readonly Dictionary<string, (string UserName, string Role, string Description)> DemoAccounts = new()
    {
        ["schooladmin"] = ("schooladmin", AppRoles.SchoolAdmin, "مدیر مدرسه — دسترسی کامل اداری"),
        ["teacher1"] = ("teacher1", AppRoles.Teacher, "معلم دارای کلاس و درس — پنل تدریس"),
        ["student01"] = ("student01", AppRoles.Student, "دانش‌آموز همان کلاس — پنل دانش‌آموز"),
        ["parent01"] = ("parent01", AppRoles.Parent, "والد همان دانش‌آموز — پنل والدین"),
    };

    private async Task<bool> CanUseDemoToolsAsync()
    {
        if (!env.IsDevelopment()) return false;
        var userIdRaw = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdRaw, out var uid)) return false;
        var role = User.FindFirst("active_role")?.Value ?? "";
        var perms = await permissions.GetEffectivePermissionsAsync(uid, role);
        // فقط مدیر فنی (پلتفرم) یا مدیر مدرسه با دسترسی مدیریت کاربران
        return perms.Contains("*") || perms.Contains(Permissions.UserManage) || perms.Contains(Permissions.SchoolManage);
    }

    /// <summary>صفحهٔ حساب‌های نمایشی — فقط Development.</summary>
    [HttpGet("/Development/DemoAccounts")]
    public async Task<IActionResult> Index()
    {
        if (!await CanUseDemoToolsAsync()) return NotFound();
        var accounts = new List<DemoAccountRow>();
        foreach (var (key, info) in DemoAccounts)
        {
            var user = await userManager.FindByNameAsync(info.UserName);
            if (user is null) continue;
            accounts.Add(new DemoAccountRow
            {
                UserName = info.UserName,
                RoleFa = AppRoles.ToFa(info.Role),
                Description = info.Description,
                ActiveRole = info.Role,
            });
        }
        ViewData["Accounts"] = accounts;
        return View();
    }

    /// <summary>ورود آزمایشی کنترل‌شده به حساب نمایشی (فقط Development + حساب‌های seed شده).</summary>
    [HttpPost("/Development/DemoAccounts/Login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LoginAs(string userName)
    {
        if (!await CanUseDemoToolsAsync()) return NotFound();
        if (!DemoAccounts.TryGetValue(userName ?? "", out var info)) return NotFound();
        var user = await userManager.FindByNameAsync(info.UserName);
        if (user is null) return NotFound();

        // خروج از حساب فعلی و ورود به حساب نمایشی — کلیهٔ کلیه‌ها (school_id/active_role)
        // توسط ApplicationUserClaimsPrincipalFactory از خود رکورد کاربر ساخته می‌شود
        await signInManager.SignOutAsync();
        await signInManager.SignInAsync(user, isPersistent: false);
        return RedirectToAction("Index", "Account");
    }

    public sealed class DemoAccountRow
    {
        public string UserName { get; set; } = string.Empty;
        public string RoleFa { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string ActiveRole { get; set; } = string.Empty;
    }
}