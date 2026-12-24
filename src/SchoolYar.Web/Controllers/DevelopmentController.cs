using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Identity;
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
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IWebHostEnvironment env,
    IPermissionEvaluator permissions) : Controller
{
    /// <summary>حساب‌های نمایشی مجاز برای ورود آزمایشی (دادهٔ seed شدهٔ مستقل) + مسیر پرتال هر نقش.</summary>
    private static readonly Dictionary<string, (string UserName, string Role, string Description, string PortalRoute)> DemoAccounts = new()
    {
        ["schooladmin"] = ("schooladmin", AppRoles.SchoolAdmin, "مدیر مدرسه — دسترسی کامل اداری و مدیریت سامانه", "/Dashboard"),
        ["teacher1"] = ("teacher1", AppRoles.Teacher, "معلم دارای کلاس و درس — میز کار، تصحیح و دفتر نمرات", "/TeacherPortal"),
        ["student01"] = ("student01", AppRoles.Student, "دانش‌آموز همان کلاس — تکالیف، نمرات و کلاس مجازی", "/StudentPortal"),
        ["parent08"] = ("parent08", AppRoles.Parent, "والد همان دانش‌آموز — علی چمرانی (پدر) — رصد پیشرفت و درخواست جلسه", "/ParentPortal"),
        // OR-08.2 TASK 01: حساب مشاور (فقط در محیط Test/Development — DevelopmentController در محیط تست هم فعال است)
        ["counselor1"] = ("counselor1", AppRoles.Counselor, "مشاور مدرسه — میز کار مشاور، پرونده‌های مشاوره، ارجاعات و جلسات مشاوره", "/Counselor"),
    };

    /// <summary>آواتار هر نقش (آیکون Bootstrap + رنگ) — تصویر یا آواتار کارت.</summary>
    private static (string Icon, string Color) RoleAvatar(string role) => role switch
    {
        AppRoles.SchoolAdmin => ("bi bi-shield-lock", "#0f4c81"),
        AppRoles.Teacher => ("bi bi-mortarboard", "#4338ca"),
        AppRoles.Student => ("bi bi-backpack", "#0d9488"),
        AppRoles.Parent => ("bi bi-heart", "#7c5e48"),
        AppRoles.Counselor => ("bi bi-person-hearts", "#0e7490"),
        _ => ("bi bi-person", "#52606d"),
    };

    private async Task<bool> CanUseDemoToolsAsync()
    {
        if (!env.IsDevelopment()) return false;
        // ارزیاب فنی: مدیران فنی/مدرسه + کاربران نمایشیِ فعال (برای جابه‌جایی نقش و بازگشت به مدیر).
        // LoginAs فقط روی حساب‌های نمایشیِ whitelist کار می‌کند — نه حساب واقعی، نه رمز عمومی، نه جعل نقش.
        var currentUserName = User.Identity?.Name;
        if (!string.IsNullOrEmpty(currentUserName) && DemoAccounts.ContainsKey(currentUserName))
            return true;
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

            // مدرسهٔ فعال حساب (از تخصیص‌های فعال)
            var assignment = await db.UserSchoolRoles.IgnoreQueryFilters().AsNoTracking()
                .Where(r => r.UserId == user.Id && r.IsActive)
                .OrderByDescending(r => r.Role == info.Role)
                .FirstOrDefaultAsync();
            var schoolName = assignment is not null
                ? await db.Schools.IgnoreQueryFilters().AsNoTracking()
                    .Where(s => s.SchoolId == assignment.SchoolId)
                    .Select(s => s.Name).FirstOrDefaultAsync()
                : null;

            // کلاس مرتبط (برای دانش‌آموز)
            string? className = null;
            if (info.Role == AppRoles.Student)
            {
                className = await db.Students.IgnoreQueryFilters().AsNoTracking()
                    .Where(s => s.UserId == user.Id && !s.IsDeleted)
                    .Select(s => s.Classroom!.Name)
                    .FirstOrDefaultAsync();
            }

            // توضیح والد از دادهٔ واقعی رابطه استخراج می‌شود (Phase 4 §9 — بدون Hardcode نسبت)
            var description = info.Description;
            if (info.Role == AppRoles.Parent)
            {
                var guardian = await db.Guardians.IgnoreQueryFilters().AsNoTracking()
                    .FirstOrDefaultAsync(g => g.UserId == user.Id && !g.IsDeleted);
                if (guardian is not null)
                {
                    var link = await db.StudentGuardians.IgnoreQueryFilters().AsNoTracking()
                        .Where(l => l.GuardianId == guardian.Id && !l.IsDeleted)
                        .OrderByDescending(l => l.IsPrimary).ThenBy(l => l.ContactPriority)
                        .Select(l => new { l.Relationship, l.StudentId }).FirstOrDefaultAsync();
                    if (link is not null)
                    {
                        var relFa = link.Relationship.ToString() switch
                        {
                            "Father" => "پدر", "Mother" => "مادر", "Grandfather" => "پدربزرگ",
                            "Grandmother" => "مادربزرگ", _ => "سرپرست",
                        };
                        var child = await db.Students.IgnoreQueryFilters().AsNoTracking()
                            .Where(s => s.Id == link.StudentId && !s.IsDeleted)
                            .Select(s => s.FirstName + " " + s.LastName).FirstOrDefaultAsync();
                        description = $"سرپرست {child} ({relFa}) — رصد پیشرفت، نمرات و درخواست جلسه";
                    }
                }
            }

            var (icon, color) = RoleAvatar(info.Role);
            accounts.Add(new DemoAccountRow
            {
                UserName = info.UserName,
                DisplayName = string.IsNullOrWhiteSpace(user.FullName) ? info.UserName : user.FullName!,
                RoleFa = AppRoles.ToFa(info.Role),
                Description = description,
                ActiveRole = info.Role,
                SchoolName = schoolName,
                ClassName = className,
                AvatarIcon = icon,
                AvatarColor = color,
                PortalRoute = info.PortalRoute,
            });
        }
        ViewData["Accounts"] = accounts;
        return View("DemoAccounts");
    }

    /// <summary>ورود آزمایشی کنترل‌شده به حساب نمایشی (فقط Development + حساب‌های seed شده).
    /// پس از ورود، کاربر مستقیماً به داشبورد اختصاصی نقش خود هدایت می‌شود (§3).</summary>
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
        // هدایت مستقیم به داشبورد اختصاصی همان نقش
        return Redirect(info.PortalRoute);
    }

    public sealed class DemoAccountRow
    {
        public string UserName { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string RoleFa { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string ActiveRole { get; set; } = string.Empty;
        public string? SchoolName { get; set; }
        public string? ClassName { get; set; }
        public string AvatarIcon { get; set; } = "bi bi-person";
        public string AvatarColor { get; set; } = "#52606d";
        public string PortalRoute { get; set; } = "/";
    }
}