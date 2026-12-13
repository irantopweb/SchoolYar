using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class GuardiansController(SchoolYarDbContext db, IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    [HttpGet]
    [HasPermission(Permissions.GuardianView)]
    public async Task<IActionResult> Index(string? search, int page = 1, int pageSize = 25)
    {
        pageSize = PagedListViewModel<GuardianListRow>.AllowedPageSizes.Contains(pageSize) ? pageSize : 25;
        page = Math.Max(1, page);
        var query = db.Guardians.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(g => g.FirstName.Contains(s) || g.LastName.Contains(s) || g.Mobile.Contains(s));
        }
        var total = await query.CountAsync();
        var entities = await query
            .OrderByDescending(g => g.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(g => new
            {
                g.Id,
                g.FirstName,
                g.LastName,
                g.Mobile,
                g.Occupation,
                StudentsCount = g.StudentLinks.Count(sg => !sg.IsDeleted),
                g.IsActive,
            })
            .ToListAsync();
        var items = entities.Select(g => new GuardianListRow
        {
            Id = g.Id,
            FullName = g.FirstName + " " + g.LastName,
            Mobile = g.Mobile,
            Occupation = g.Occupation,
            StudentsCount = g.StudentsCount,
            IsActive = g.IsActive,
        }).ToList();
        var model = new PagedListViewModel<GuardianListRow> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
        ViewData["Query"] = new ListQueryParameters { Search = search, Page = page, PageSize = pageSize };
        ViewData["TotalCount"] = total;
        ViewData["Page"] = page;
        ViewData["PageSize"] = pageSize;
        ViewData["PagerBaseUrl"] = Url.Action("Index", "Guardians");
        return View(model);
    }

    [HttpGet]
    [HasPermission(Permissions.GuardianCreate)]
    public IActionResult Create() => View("Form", new GuardianFormViewModel());

    [HttpPost]
    [HasPermission(Permissions.GuardianCreate)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(GuardianFormViewModel model)
    {
        if (SchoolId is null || !ModelState.IsValid) return View("Form", model);
        var guardian = new Guardian
        {
            SchoolId = SchoolId.Value,
            FirstName = model.FirstName.Trim(),
            LastName = model.LastName.Trim(),
            NationalId = model.NationalId?.Trim(),
            Mobile = model.Mobile.Trim(),
            Occupation = model.Occupation?.Trim(),
            Address = model.Address?.Trim(),
            Email = model.Email?.Trim(),
            IsActive = true,
        };
        db.Guardians.Add(guardian);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(Guardian), guardian.Id.ToString(), AuditAction.Create,
            summaryFa: $"والد «{guardian.FirstName} {guardian.LastName}» ایجاد شد.");
        TempData["Success"] = "والد با موفقیت ثبت شد.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    [HasPermission(Permissions.GuardianEdit)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var g = await db.Guardians.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFound();
        return View("Form", new GuardianFormViewModel
        {
            Id = g.Id, FirstName = g.FirstName, LastName = g.LastName,
            NationalId = g.NationalId, Mobile = g.Mobile,
            Occupation = g.Occupation, Address = g.Address, Email = g.Email, IsActive = g.IsActive,
        });
    }

    [HttpPost]
    [HasPermission(Permissions.GuardianEdit)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, GuardianFormViewModel model)
    {
        if (!ModelState.IsValid) return View("Form", model);
        var g = await db.Guardians.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFound();
        var before = new { g.FirstName, g.LastName, g.Mobile, g.Occupation, g.IsActive };
        g.FirstName = model.FirstName.Trim();
        g.LastName = model.LastName.Trim();
        g.NationalId = model.NationalId?.Trim();
        g.Mobile = model.Mobile.Trim();
        g.Occupation = model.Occupation?.Trim();
        g.Address = model.Address?.Trim();
        g.Email = model.Email?.Trim();
        g.IsActive = model.IsActive;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(Guardian), id.ToString(), AuditAction.Update,
            AuditService.Diff(before, new { g.FirstName, g.LastName, g.Mobile, g.Occupation, g.IsActive }),
            summaryFa: "اطلاعات والد ویرایش شد.");
        TempData["Success"] = "تغییرات ذخیره شد.";
        return RedirectToAction(nameof(Index));
    }
}