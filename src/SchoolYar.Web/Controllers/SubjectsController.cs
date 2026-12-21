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
public class SubjectsController(SchoolYarDbContext db, IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Index()
    {
        var sid = SchoolId;
        if (sid is null) return View(new List<SubjectRow>());
        var items = await db.Subjects.AsNoTracking().Where(s => s.SchoolId == sid)
            .OrderBy(s => s.Name)
            .Select(s => new SubjectRow
            {
                Id = s.Id,
                Name = s.Name,
                Code = s.Code,
                WeeklyHours = s.WeeklyHours,
                Coefficient = s.Coefficient,
                SlotCount = db.ScheduleSlots.Count(x => x.SubjectId == s.Id && !x.IsDeleted),
                IsActive = s.IsActive,
            })
            .ToListAsync();
        return View(items);
    }

    [HttpGet]
    [HasPermission(Permissions.ScheduleManage)]
    public IActionResult Create() => View("Form", new SubjectFormViewModel());

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(SubjectFormViewModel model)
    {
        if (SchoolId is null) { TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست."; return RedirectToAction(nameof(Index)); }
        if (!ModelState.IsValid) return View("Form", model);
        var sid = SchoolId.Value;
        if (await db.Subjects.IgnoreQueryFilters().AnyAsync(s => s.SchoolId == sid && s.Name == model.Name.Trim()))
        {
            ModelState.AddModelError(nameof(model.Name), "درسی با همین نام در این مدرسه وجود دارد.");
            return View("Form", model);
        }
        // OR-05 TASK A05: ضریب صفر یا منفی بدون قاعدهٔ معتبر رد می‌شود (پیش‌فرض معتبر ۱ است)
        if (model.Coefficient <= 0m)
        {
            ModelState.AddModelError(nameof(model.Coefficient), "ضریب درس باید بزرگ‌تر از صفر باشد؛ برای وزن برابر، مقدار ۱ را وارد کنید.");
            return View("Form", model);
        }
        var subject = new Subject
        {
            SchoolId = sid,
            Name = model.Name.Trim(),
            Code = string.IsNullOrWhiteSpace(model.Code) ? null : model.Code.Trim(),
            WeeklyHours = model.WeeklyHours,
            Coefficient = model.Coefficient,
            IsActive = model.IsActive,
            IsHeavy = model.IsHeavy,
            MorningPreferred = model.MorningPreferred,
        };
        db.Subjects.Add(subject);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(Subject), subject.Id.ToString(), AuditAction.Create,
            summaryFa: $"درس «{subject.Name}» ایجاد شد.");
        TempData["Success"] = "درس ثبت شد.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    [HasPermission(Permissions.ScheduleManage)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var subject = await db.Subjects.FirstOrDefaultAsync(s => s.Id == id);
        if (subject is null) return NotFound();
        return View("Form", new SubjectFormViewModel
        {
            Id = subject.Id, Name = subject.Name, Code = subject.Code,
            WeeklyHours = subject.WeeklyHours, Coefficient = subject.Coefficient, IsActive = subject.IsActive,
            IsHeavy = subject.IsHeavy, MorningPreferred = subject.MorningPreferred,
        });
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, SubjectFormViewModel model)
    {
        if (id != model.Id) return NotFound();
        // OR-05 TASK A05: ضریب صفر یا منفی بدون قاعدهٔ معتبر رد می‌شود
        if (model.Coefficient <= 0m)
            ModelState.AddModelError(nameof(model.Coefficient), "ضریب درس باید بزرگ‌تر از صفر باشد؛ برای وزن برابر، مقدار ۱ را وارد کنید.");
        if (!ModelState.IsValid) return View("Form", model);
        var subject = await db.Subjects.FirstOrDefaultAsync(s => s.Id == id);
        if (subject is null) return NotFound();
        var before = new { subject.Name, subject.Code, subject.WeeklyHours, subject.Coefficient, subject.IsActive, subject.IsHeavy, subject.MorningPreferred };
        subject.Name = model.Name.Trim();
        subject.Code = string.IsNullOrWhiteSpace(model.Code) ? null : model.Code.Trim();
        subject.WeeklyHours = model.WeeklyHours;
        subject.Coefficient = model.Coefficient;
        subject.IsActive = model.IsActive;
        subject.IsHeavy = model.IsHeavy;
        subject.MorningPreferred = model.MorningPreferred;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(Subject), id.ToString(), AuditAction.Update,
            AuditService.Diff(before, new { subject.Name, subject.Code, subject.WeeklyHours, subject.Coefficient, subject.IsActive, subject.IsHeavy, subject.MorningPreferred }),
            summaryFa: "اطلاعات درس ویرایش شد.");
        TempData["Success"] = "تغییرات درس ذخیره شد.";
        return RedirectToAction(nameof(Index));
    }
}