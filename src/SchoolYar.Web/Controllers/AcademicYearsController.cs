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
public class AcademicYearsController(SchoolYarDbContext db, IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    [HttpGet]
    [HasPermission(Permissions.ClassroomView)]
    public async Task<IActionResult> Index()
    {
        var entities = await db.AcademicYears.AsNoTracking()
            .OrderByDescending(y => y.StartJalaliYear)
            .ToListAsync();
        var items = entities.Select(y => new AcademicYearRow
        {
            Id = y.Id,
            Title = y.Title,
            StartJalali = PersianDateHelper.ToJalaliString(y.StartDate),
            EndJalali = PersianDateHelper.ToJalaliString(y.EndDate),
            IsCurrent = y.IsCurrent,
            ClassroomCount = db.Classrooms.Count(c => c.AcademicYearId == y.Id && !c.IsDeleted),
        }).ToList();
        return View(items);
    }

    [HttpPost]
    [HasPermission(Permissions.AcademicYearManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetCurrent(Guid id)
    {
        var year = await db.AcademicYears.FirstOrDefaultAsync(y => y.Id == id);
        if (year is null) return NotFound();
        // تنها یک سال فعال: غیرفعال‌سازی بقیه در یک تراکنش
        using var tx = await db.Database.BeginTransactionAsync();
        await db.AcademicYears.Where(y => y.SchoolId == year.SchoolId && y.IsCurrent && y.Id != id)
            .ExecuteUpdateAsync(s => s.SetProperty(y => y.IsCurrent, false));
        year.IsCurrent = true;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        await auditService.LogStatusChangeAsync(nameof(AcademicYear), id.ToString(), "—", "سال تحصیلی فعال",
            summaryFa: $"سال تحصیلی «{year.Title}» به‌عنوان سال فعال تعیین شد.");
        TempData["Success"] = "سال تحصیلی فعال تغییر کرد.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    [HasPermission(Permissions.AcademicYearManage)]
    public IActionResult Create() => View("Form", new AcademicYearFormViewModel());

    [HttpPost]
    [HasPermission(Permissions.AcademicYearManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AcademicYearFormViewModel model)
    {
        if (SchoolId is null || !ModelState.IsValid) return View("Form", model);
        if (!PersianDateHelper.TryParseJalali(model.StartDateJalali, out var start) ||
            !PersianDateHelper.TryParseJalali(model.EndDateJalali, out var end) || end <= start)
        {
            ModelState.AddModelError(nameof(model.EndDateJalali), "بازه تاریخ معتبر نیست (پایان باید بعد از شروع باشد).");
            return View("Form", model);
        }
        var sid = SchoolId.Value;
        var startJalaliYear = int.Parse(PersianDateHelper.ToJalaliString(start).Split('/')[0]);
        if (await db.AcademicYears.IgnoreQueryFilters().AnyAsync(y => y.SchoolId == sid && y.StartJalaliYear == startJalaliYear))
        {
            ModelState.AddModelError(nameof(model.StartDateJalali), "سال تحصیلی با همین سال شروع قبلاً ثبت شده است.");
            return View("Form", model);
        }
        var year = new AcademicYear
        {
            SchoolId = sid,
            Title = model.Title.Trim(),
            StartJalaliYear = startJalaliYear,
            StartDate = PersianDateHelper.JalaliToUtc(start),
            EndDate = PersianDateHelper.JalaliToUtc(end),
            IsCurrent = model.IsCurrent,
        };
        if (year.IsCurrent)
            await db.AcademicYears.Where(y => y.SchoolId == sid && y.IsCurrent)
                .ExecuteUpdateAsync(s => s.SetProperty(y => y.IsCurrent, false));
        db.AcademicYears.Add(year);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AcademicYear), year.Id.ToString(), AuditAction.Create,
            summaryFa: $"سال تحصیلی «{year.Title}» ایجاد شد.");
        TempData["Success"] = "سال تحصیلی ثبت شد.";
        return RedirectToAction(nameof(Index));
    }
    [HttpGet]
    [HasPermission(Permissions.AcademicYearManage)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var year = await db.AcademicYears.FirstOrDefaultAsync(y => y.Id == id);
        if (year is null) return NotFound();
        var model = new AcademicYearFormViewModel
        {
            Id = year.Id,
            Title = year.Title,
            StartDateJalali = PersianDateHelper.ToJalaliString(year.StartDate),
            EndDateJalali = PersianDateHelper.ToJalaliString(year.EndDate),
            IsCurrent = year.IsCurrent,
        };
        return View("Form", model);
    }

    [HttpPost]
    [HasPermission(Permissions.AcademicYearManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, AcademicYearFormViewModel model)
    {
        if (id != model.Id) return NotFound();
        var year = await db.AcademicYears.FirstOrDefaultAsync(y => y.Id == id);
        if (year is null) return NotFound();

        if (!PersianDateHelper.TryParseJalali(model.StartDateJalali, out var start) ||
            !PersianDateHelper.TryParseJalali(model.EndDateJalali, out var end) || end <= start)
        {
            ModelState.AddModelError(nameof(model.EndDateJalali), "بازه تاریخ معتبر نیست (پایان باید بعد از شروع باشد).");
            return View("Form", model);
        }

        var startJalaliYear = int.Parse(PersianDateHelper.ToJalaliString(start).Split('/')[0]);
        if (await db.AcademicYears.IgnoreQueryFilters().AnyAsync(y => y.SchoolId == year.SchoolId && y.StartJalaliYear == startJalaliYear && y.Id != id))
        {
            ModelState.AddModelError(nameof(model.StartDateJalali), "سال تحصیلی با همین سال شروع قبلاً ثبت شده است.");
            return View("Form", model);
        }

        var before = new { year.Title, year.StartDate, year.EndDate, year.IsCurrent };
        year.Title = model.Title.Trim();
        year.StartJalaliYear = startJalaliYear;
        year.StartDate = PersianDateHelper.JalaliToUtc(start);
        year.EndDate = PersianDateHelper.JalaliToUtc(end);
        if (model.IsCurrent && !year.IsCurrent)
            await db.AcademicYears.Where(y => y.SchoolId == year.SchoolId && y.IsCurrent && y.Id != id)
                .ExecuteUpdateAsync(s => s.SetProperty(y => y.IsCurrent, false));
        year.IsCurrent = model.IsCurrent;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AcademicYear), id.ToString(), AuditAction.Update,
            AuditService.Diff(before, new { year.Title, year.StartDate, year.EndDate, year.IsCurrent }),
            summaryFa: "سال تحصیلی ویرایش شد.");
        TempData["Success"] = "تغییرات سال تحصیلی ذخیره شد.";
        return RedirectToAction(nameof(Index));
    }
}