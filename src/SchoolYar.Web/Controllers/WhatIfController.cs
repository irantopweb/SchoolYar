using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;

namespace SchoolYar.Web.Controllers;

/// <summary>
/// شبیه‌ساز What-If (Phase 2 — بخش ۷): محیطی مستقل برای آزمایش سناریوهای فرضی
/// (تغییر تعداد معلمان/کلاس‌ها/روزها/ساعات/ظرفیت‌ها) بدون تغییر داده‌های عملیاتی.
/// نتیجهٔ شبیه‌سازی تا تأیید صریح مدیر وارد برنامهٔ عملیاتی نمی‌شود — این صفحه
/// فقط گزارش مقایسه‌ای تولید می‌کند و هیچ endpointی برای اعمال آن وجود ندارد.
/// </summary>
[Authorize]
public class WhatIfController(
    SchoolYarDbContext db,
    WhatIfSimulator simulator) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Index(Guid? yearId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var year = await ResolveYearAsync(sid.Value, yearId);
        ViewData["YearId"] = year?.Id;
        ViewData["YearTitle"] = year?.Title;
        ViewData["Teachers"] = await db.StaffMembers.IgnoreQueryFilters()
            .Where(t => t.SchoolId == sid && t.IsActive && !t.IsDeleted && t.Position == StaffPosition.Teacher)
            .OrderBy(t => t.FirstName).ThenBy(t => t.LastName)
            .Select(t => new { t.Id, Name = t.FirstName + " " + t.LastName })
            .ToListAsync();
        ViewData["Subjects"] = await db.Subjects.IgnoreQueryFilters()
            .Where(s => s.SchoolId == sid && s.IsActive && !s.IsDeleted)
            .OrderBy(s => s.Name)
            .Select(s => new { s.Id, s.Name, s.WeeklyHours })
            .ToListAsync();
        return View();
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Simulate(
        Guid yearId, int teacherDelta = 0, List<Guid>? removedTeacherIds = null,
        string? addedClassroomNames = null, List<int>? closedDays = null,
        Dictionary<Guid, int>? subjectHours = null)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var year = await ResolveYearAsync(sid.Value, yearId is Guid y ? y : null);
        if (year is null) return NotFound();

        var added = (addedClassroomNames ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(n => n.Length > 0)
            .Select(n => (Name: n, StudentCount: 25))
            .ToList();

        var config = new WhatIfConfiguration
        {
            TeacherDelta = teacherDelta,
            RemovedTeacherIds = removedTeacherIds ?? [],
            AddedClassrooms = added,
            ClosedDays = closedDays ?? [],
            SubjectHoursChanges = subjectHours ?? new Dictionary<Guid, int>(),
        };
        var result = await simulator.SimulateAsync(sid.Value, year.Id, config);
        ViewData["YearId"] = year.Id;
        ViewData["YearTitle"] = year.Title;
        return View("Result", result);
    }

    private async Task<AcademicYear?> ResolveYearAsync(Guid sid, Guid? yearId)
    {
        var query = db.AcademicYears.IgnoreQueryFilters().Where(y => y.SchoolId == sid && !y.IsDeleted);
        if (yearId is Guid y)
        {
            var year = await query.FirstOrDefaultAsync(x => x.Id == y);
            if (year is not null) return year;
        }
        return await query.OrderByDescending(x => x.IsCurrent).ThenByDescending(x => x.StartJalaliYear).FirstOrDefaultAsync();
    }
}