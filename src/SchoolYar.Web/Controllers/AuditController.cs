using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Web.Security;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class AuditController(SchoolYarDbContext db) : Controller
{
    [HttpGet]
    [HasPermission(Permissions.AuditView)]
    public async Task<IActionResult> Index(string? entityType, string? search, int page = 1, int pageSize = 25)
    {
        pageSize = PagedListViewModel<AuditListRow>.AllowedPageSizes.Contains(pageSize) ? pageSize : 25;
        page = Math.Max(1, page);
        var query = db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(entityType))
            query = query.Where(a => a.EntityType == entityType);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(a => (a.UserName != null && a.UserName.Contains(s)) || (a.SummaryFa != null && a.SummaryFa.Contains(s)));
        }
        var total = await query.CountAsync();
        var entities = await query
            .OrderByDescending(a => a.OccurredAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();
        var items = entities.Select(a => new AuditListRow
        {
            Id = a.Id,
            EntityTypeFa = EntityTypeFa(a.EntityType),
            EntityId = a.EntityId,
            ActionFa = ActionFa(a.Action),
            UserName = a.UserName ?? "—",
            OccurredAtJalali = PersianDateHelper.ToJalaliDateTimeString(a.OccurredAt),
            SummaryFa = a.SummaryFa ?? "",
        }).ToList();
        var model = new PagedListViewModel<AuditListRow> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
        ViewData["TotalCount"] = total;
        ViewData["Page"] = page;
        ViewData["PageSize"] = pageSize;
        ViewData["PagerBaseUrl"] = Url.Action("Index", "Audit");
        ViewData["Query"] = new ListQueryParameters { Search = search, Status = entityType };
        ViewData["EntityTypes"] = await db.AuditLogs.AsNoTracking().Select(a => a.EntityType).Distinct().ToListAsync();
        return View(model);
    }

    public static string EntityTypeFa(string t) => t switch
    {
        "Student" => "دانش‌آموز",
        "Guardian" => "والد",
        "AdmissionRequest" => "درخواست پذیرش",
        "Classroom" => "کلاس",
        "AcademicYear" => "سال تحصیلی",
        "StaffMember" => "کارمند",
        "ApplicationUser" => "کاربر",
        _ => t,
    };

    public static string ActionFa(AuditAction a) => a switch
    {
        AuditAction.Create => "ایجاد",
        AuditAction.Update => "ویرایش",
        AuditAction.StatusChange => "تغییر وضعیت",
        AuditAction.SoftDelete => "حذف منطقی",
        AuditAction.HardDelete => "حذف دائم",
        AuditAction.Login => "ورود",
        AuditAction.Logout => "خروج",
        AuditAction.PasswordChange => "تغییر رمز",
        AuditAction.RoleChange => "تغییر نقش",
        AuditAction.PermissionChange => "تغییر مجوز",
        _ => a.ToString(),
    };
}

public class AuditListRow
{
    public long Id { get; set; }
    public string EntityTypeFa { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string ActionFa { get; set; } = string.Empty;
    public string? UserName { get; set; }
    public string OccurredAtJalali { get; set; } = string.Empty;
    public string SummaryFa { get; set; } = string.Empty;
}