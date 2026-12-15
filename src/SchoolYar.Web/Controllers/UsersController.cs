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
using SchoolYar.Web.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class UsersController(
    SchoolYarDbContext db,
    UserManager<ApplicationUser> userManager,
    IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    [HttpGet]
    [HasPermission(Permissions.UserManage)]
    public async Task<IActionResult> Index(string? search)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var userIds = await db.UserSchoolRoles.IgnoreQueryFilters()
            .Where(r => r.SchoolId == sid)
            .Select(r => r.UserId).Distinct().ToListAsync();

        var query = db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(u => (u.UserName != null && u.UserName.Contains(s)) || u.FirstName.Contains(s) || u.LastName.Contains(s));
        }
        var users = await query.OrderBy(u => u.UserName).ToListAsync();

        var rolesByUser = await db.UserSchoolRoles.IgnoreQueryFilters()
            .Where(r => r.SchoolId == sid && userIds.Contains(r.UserId))
            .Select(r => new { r.UserId, r.Role })
            .ToListAsync();

        var model = users.Select(u => new UserListRow
        {
            Id = u.Id,
            UserName = u.UserName ?? "",
            FullName = u.FullName,
            Email = u.Email,
            IsActive = u.IsActiveAccount,
            Roles = string.Join("، ", rolesByUser.Where(r => r.UserId == u.Id).Select(r => AppRoles.ToFa(r.Role))),
        }).ToList();
        ViewData["Search"] = search;
        return View(model);
    }

    [HttpPost]
    [HasPermission(Permissions.UserManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(Guid id)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return NotFound();
        var selfId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (selfId is not null && user.Id == Guid.Parse(selfId))
        {
            TempData["Error"] = "غیرفعال‌سازی حساب خود مجاز نیست.";
            return RedirectToAction(nameof(Index));
        }
        var before = user.IsActiveAccount;
        user.IsActiveAccount = !before;
        await userManager.UpdateAsync(user);
        await auditService.LogAsync(nameof(ApplicationUser), id.ToString(), AuditAction.Update,
            [new AuditFieldChange("فعال", before ? "بله" : "خیر", user.IsActiveAccount ? "بله" : "خیر")],
            summaryFa: $"وضعیت حساب «{user.FullName}» به {(user.IsActiveAccount ? "فعال" : "غیرفعال")} تغییر کرد.");
        TempData["Success"] = "وضعیت حساب تغییر کرد.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [HasPermission(Permissions.RoleAssign)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignRole(Guid userId, string role)
    {
        var sid = SchoolId;
        if (sid is null || !AppRoles.All.Contains(role) || role == AppRoles.PlatformAdmin)
        {
            TempData["Error"] = "نقش انتخاب‌شده معتبر نیست.";
            return RedirectToAction(nameof(Index));
        }
        var exists = await db.UserSchoolRoles.IgnoreQueryFilters()
            .AnyAsync(r => r.SchoolId == sid && r.UserId == userId && r.Role == role);
        if (exists)
        {
            TempData["Error"] = "این نقش قبلاً به کاربر تخصیص داده شده است.";
            return RedirectToAction(nameof(Index));
        }
        db.UserSchoolRoles.Add(new UserSchoolRole { SchoolId = sid.Value, UserId = userId, Role = role, IsActive = true });
        await db.SaveChangesAsync();
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is not null)
            await userManager.AddToRoleAsync(user, role);
        await auditService.LogAsync(nameof(ApplicationUser), userId.ToString(), AuditAction.RoleChange,
            [new AuditFieldChange("نقش", "—", AppRoles.ToFa(role))],
            summaryFa: $"نقش «{AppRoles.ToFa(role)}» به کاربر تخصیص داده شد.");
        TempData["Success"] = "نقش تخصیص داده شد.";
        return RedirectToAction(nameof(Index));
    }
    // ---------- ایجاد کاربر ----------
    [HttpGet]
    [HasPermission(Permissions.UserManage)]
    public IActionResult Create() => View("Form", new UserFormViewModel { RoleOptions = BuildRoleOptions() });

    [HttpPost]
    [HasPermission(Permissions.UserManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(UserFormViewModel model)
    {
        var sid = SchoolId;
        if (sid is null)
        {
            ModelState.AddModelError(string.Empty, "این کاربر به مدرسه‌ای متصل نیست.");
            model.RoleOptions = BuildRoleOptions();
            return View("Form", model);
        }

        var uname = model.UserName?.Trim() ?? string.Empty;
        if (uname.Length is < 3 or > 50 || !uname.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-'))
            ModelState.AddModelError(nameof(model.UserName), "نام کاربری باید ۳ تا ۵۰ کاراکتر شامل حروف، رقم، نقطه، خط تیره یا زیرخط باشد.");

        if (string.IsNullOrWhiteSpace(model.Role) || !AppRoles.All.Contains(model.Role) || model.Role == AppRoles.PlatformAdmin)
            ModelState.AddModelError(nameof(model.Role), "نقش انتخاب‌شده معتبر نیست.");

        if (!string.IsNullOrWhiteSpace(model.NationalId) &&
            (model.NationalId.Trim().Length != 10 || !model.NationalId.Trim().All(char.IsDigit)))
            ModelState.AddModelError(nameof(model.NationalId), "کد ملی باید ۱۰ رقم باشد.");

        if (!string.IsNullOrWhiteSpace(model.Password) && model.Password.Length < 6)
            ModelState.AddModelError(nameof(model.Password), "رمز عبور باید حداقل ۶ کاراکتر باشد.");

        if (uname.Length >= 3 && await userManager.FindByNameAsync(uname) is not null)
            ModelState.AddModelError(nameof(model.UserName), "این نام کاربری قبلاً ثبت شده است.");

        if (!ModelState.IsValid)
        {
            model.RoleOptions = BuildRoleOptions();
            return View("Form", model);
        }

        var user = new ApplicationUser
        {
            UserName = uname,
            Email = model.Email?.Trim(),
            EmailConfirmed = true,
            FirstName = model.FirstName.Trim(),
            LastName = model.LastName.Trim(),
            PhoneNumber = model.PhoneNumber?.Trim(),
            NationalId = string.IsNullOrWhiteSpace(model.NationalId) ? null : model.NationalId.Trim(),
            IsActiveAccount = model.IsActiveAccount,
            ActiveRole = model.Role,
        };

        var generated = string.IsNullOrWhiteSpace(model.Password);
        var password = generated ? GenerateTempPassword() : model.Password!;
        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description);
            model.RoleOptions = BuildRoleOptions();
            return View("Form", model);
        }

        await userManager.AddToRoleAsync(user, model.Role);
        db.UserSchoolRoles.Add(new UserSchoolRole { SchoolId = sid.Value, UserId = user.Id, Role = model.Role, IsActive = true });
        await db.SaveChangesAsync();

        await auditService.LogAsync(nameof(ApplicationUser), user.Id.ToString(), AuditAction.Create,
            summaryFa: $"کاربر «{user.FullName}» با نقش {AppRoles.ToFa(model.Role)} ایجاد شد.");

        if (generated)
            TempData["Warning"] = $"رمز عبور موقت کاربر «{user.UserName}»: {password} — لطفاً آن را تغییر دهید.";
        TempData["Success"] = "کاربر ایجاد شد.";
        return RedirectToAction(nameof(Index));
    }
    // ---------- ویرایش کاربر (نام کاربری و نقش ثابت؛ از طریق تخصیص نقش) ----------
    [HttpGet]
    [HasPermission(Permissions.UserManage)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return NotFound();
        var sid = SchoolId;
        var role = sid is null ? null : await db.UserSchoolRoles.IgnoreQueryFilters()
            .Where(r => r.UserId == user.Id && r.SchoolId == sid)
            .Select(r => r.Role).FirstOrDefaultAsync();
        var model = new UserFormViewModel
        {
            Id = user.Id,
            FirstName = user.FirstName,
            LastName = user.LastName,
            UserName = user.UserName ?? string.Empty,
            Email = user.Email,
            PhoneNumber = user.PhoneNumber,
            NationalId = user.NationalId,
            Role = role ?? string.Empty,
            IsActiveAccount = user.IsActiveAccount,
            RoleOptions = BuildRoleOptions(),
        };
        return View("Form", model);
    }

    [HttpPost]
    [HasPermission(Permissions.UserManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, UserFormViewModel model)
    {
        if (id != model.Id) return NotFound();
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return NotFound();

        if (!ModelState.IsValid)
        {
            model.UserName = user.UserName ?? string.Empty;
            model.RoleOptions = BuildRoleOptions();
            return View("Form", model);
        }

        var selfId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var before = new { user.FirstName, user.LastName, user.Email, user.PhoneNumber, user.IsActiveAccount };

        user.FirstName = model.FirstName.Trim();
        user.LastName = model.LastName.Trim();
        user.Email = model.Email?.Trim();
        user.PhoneNumber = model.PhoneNumber?.Trim();
        user.NationalId = string.IsNullOrWhiteSpace(model.NationalId) ? null : model.NationalId.Trim();
        // غیرفعال‌سازی حساب خود مجاز نیست
        if (!(selfId is not null && user.Id.ToString() == selfId))
            user.IsActiveAccount = model.IsActiveAccount;

        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description);
            model.RoleOptions = BuildRoleOptions();
            return View("Form", model);
        }

        await auditService.LogAsync(nameof(ApplicationUser), id.ToString(), AuditAction.Update,
            AuditService.Diff(before, new { user.FirstName, user.LastName, user.Email, user.PhoneNumber, user.IsActiveAccount }),
            summaryFa: "اطلاعات کاربر ویرایش شد.");
        TempData["Success"] = "تغییرات کاربر ذخیره شد.";
        return RedirectToAction(nameof(Index));
    }

    private static List<SelectListItem> BuildRoleOptions() =>
        AppRoles.All.Where(r => r != AppRoles.PlatformAdmin)
            .Select(r => new SelectListItem(AppRoles.ToFa(r), r))
            .ToList();

    private static string GenerateTempPassword() => $"Sy!{Guid.NewGuid():N}"[..14];
}

public class UserListRow
{
    public Guid Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public bool IsActive { get; set; }
    public string Roles { get; set; } = string.Empty;
}
