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