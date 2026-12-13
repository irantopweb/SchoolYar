using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class StaffController(SchoolYarDbContext db, IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    [HttpGet]
    [HasPermission(Permissions.StaffView)]
    public async Task<IActionResult> Index(string? search, int page = 1, int pageSize = 25)
    {
        pageSize = PagedListViewModel<StaffListRow>.AllowedPageSizes.Contains(pageSize) ? pageSize : 25;
        page = Math.Max(1, page);
        var query = db.StaffMembers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(x => x.FirstName.Contains(s) || x.LastName.Contains(s) || x.Mobile.Contains(s));
        }
        var total = await query.CountAsync();
        var entities = await query
            .OrderByDescending(x => x.HireDate)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();
        var items = entities.Select(x => new StaffListRow
        {
            Id = x.Id,
            FullName = x.FirstName + " " + x.LastName,
            PositionFa = PositionFa(x.Position),
            Mobile = x.Mobile,
            HireDateJalali = x.HireDate.HasValue ? PersianDateHelper.ToJalaliString(x.HireDate.Value) : "—",
            IsActive = x.IsActive,
        }).ToList();
        var model = new PagedListViewModel<StaffListRow> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
        ViewData["Query"] = new ListQueryParameters { Search = search, Page = page, PageSize = pageSize };
        ViewData["TotalCount"] = total;
        ViewData["Page"] = page;
        ViewData["PageSize"] = pageSize;
        ViewData["PagerBaseUrl"] = Url.Action("Index", "Staff");
        return View(model);
    }

    [HttpGet]
    [HasPermission(Permissions.StaffManage)]
    public IActionResult Create() => View("Form", new StaffFormViewModel());

    [HttpPost]
    [HasPermission(Permissions.StaffManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(StaffFormViewModel model)
    {
        if (SchoolId is null || !ModelState.IsValid) return View("Form", model);
        var staff = new StaffMember
        {
            SchoolId = SchoolId.Value,
            FirstName = model.FirstName.Trim(),
            LastName = model.LastName.Trim(),
            NationalId = model.NationalId?.Trim(),
            Position = model.Position,
            Mobile = model.Mobile.Trim(),
            HireDate = model.HireDateJalali is { Length: > 0 } && PersianDateHelper.TryParseJalali(model.HireDateJalali, out var hd)
                ? PersianDateHelper.JalaliToUtc(hd) : null,
            IsActive = true,
        };
        db.StaffMembers.Add(staff);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(StaffMember), staff.Id.ToString(), AuditAction.Create,
            summaryFa: $"کارمند «{staff.FirstName} {staff.LastName}» ({PositionFa(staff.Position)}) ایجاد شد.");
        TempData["Success"] = "کارمند ثبت شد.";
        return RedirectToAction(nameof(Index));
    }

    public static string PositionFa(StaffPosition p) => p switch
    {
        StaffPosition.Teacher => "آموزش‌دهنده",
        StaffPosition.DeputyEducation => "معاون آموزشی",
        StaffPosition.DeputyDisciplinary => "معاون انضباطی",
        StaffPosition.Counselor => "مشاور",
        StaffPosition.FinancialOfficer => "مسئول مالی",
        StaffPosition.ExecutiveStaff => "کارمند اجرایی",
        StaffPosition.DeputyPrincipal => "معاون مدیر",
        StaffPosition.Principal => "مدیر",
        StaffPosition.HealthStaff => "کارمند بهداشت",
        StaffPosition.Librarian => "کتابدار",
        _ => p.ToString(),
    };
}