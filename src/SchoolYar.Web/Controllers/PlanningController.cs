using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.TimetableEngine;
using SchoolYar.Web.Security;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

/// <summary>
/// مرکز برنامه‌ریزی هوشمند: تحلیل امکان‌پذیری، تولید سه برنامهٔ پیشنهادی با موتور CP-SAT،
/// پیشرفت زندهٔ job، پیش‌نویس/تأیید/انتشار یک‌کلیکی و مدیریت ورودی‌های موتور
/// (صلاحیت، ظرفیت، در دسترس‌بودن، ترجیح).
/// </summary>
[Authorize]
public class PlanningController(
    SchoolYarDbContext db,
    TimetablePlanningService planning,
    TimetableJobStore jobStore,
    IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    // ===================== مرکز برنامه‌ریزی =====================

    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Index(Guid? yearId)
    {
        var sid = SchoolId;
        if (sid is null) return View(new PlanningCenterViewModel());

        var years = await db.AcademicYears.AsNoTracking()
            .Where(y => y.SchoolId == sid)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new { y.Id, y.Title, y.IsCurrent })
            .ToListAsync();
        var selected = yearId is Guid y && years.Any(x => x.Id == y)
            ? y
            : years.FirstOrDefault(x => x.IsCurrent)?.Id;

        var model = new PlanningCenterViewModel
        {
            SelectedYearId = selected,
            YearOptions = years.Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.Id == selected)).ToList(),
            ClassroomCount = await db.Classrooms.IgnoreQueryFilters().CountAsync(c => c.SchoolId == sid && c.IsActive && !c.IsDeleted),
            SubjectCount = await db.Subjects.IgnoreQueryFilters().CountAsync(s => s.SchoolId == sid && s.IsActive && !s.IsDeleted),
            TeacherCount = await db.StaffMembers.IgnoreQueryFilters().CountAsync(t => t.SchoolId == sid && t.IsActive && !t.IsDeleted && t.Position == StaffPosition.Teacher),
            QualificationCount = await db.TeacherQualifications.IgnoreQueryFilters().CountAsync(q => q.SchoolId == sid && !q.IsDeleted),
        };

        model.Plans = await db.TimetablePlans.AsNoTracking()
            .Where(p => p.SchoolId == sid && !p.IsDeleted)
            .OrderByDescending(p => p.CreatedAt)
            .Take(60)
            .Select(p => new TimetablePlanRow
            {
                Id = p.Id,
                GroupId = p.GroupId,
                Title = p.Title,
                ProfileNameFa = p.ProfileNameFa,
                Status = p.Status,
                YearTitle = p.AcademicYear!.Title,
                ObjectiveValue = p.ObjectiveValue,
                FirstSolutionAtSeconds = p.FirstSolutionAtSeconds,
                SolveDurationSeconds = p.SolveDurationSeconds,
                EntryCount = p.Entries.Count(e => !e.IsDeleted),
                FailureReasonFa = p.FailureReasonFa,
                CreatedAt = p.CreatedAt,
                PublishedAt = p.PublishedAt,
            })
            .ToListAsync();
        return View(model);
    }

    // ===================== تحلیل امکان‌پذیری =====================

    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Analysis(Guid? yearId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var year = await ResolveYearAsync(sid.Value, yearId);
        if (year is null) return NotFound();

        var report = await planning.AnalyzeAsync(sid.Value, year.Id);
        var model = new FeasibilityAnalysisViewModel
        {
            VerdictFa = report.VerdictFa,
            YearId = year.Id,
            YearTitle = year.Title,
            Issues = report.Issues
                .OrderByDescending(i => i.Severity)
                .Select(i => new FeasibilityIssueRow
                {
                    IsError = i.Severity == FeasibilitySeverity.Error,
                    MessageFa = i.MessageFa,
                    SuggestionFa = i.SuggestionFa,
                    ImpactFa = i.ImpactFa,
                })
                .ToList(),
        };
        return View(model);
    }

    // ===================== تولید (صف + job) =====================

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate(Guid yearId)
    {
        var sid = SchoolId;
        if (sid is null) { TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست."; return RedirectToAction(nameof(Index)); }
        var year = await db.AcademicYears.IgnoreQueryFilters()
            .FirstOrDefaultAsync(y => y.Id == yearId && y.SchoolId == sid && !y.IsDeleted);
        if (year is null) { TempData["Error"] = "سال تحصیلی یافت نشد."; return RedirectToAction(nameof(Index)); }

        var userId = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : (Guid?)null;
        var (groupId, _) = await planning.EnqueueGenerationAsync(sid.Value, year.Id, userId);
        if (groupId == Guid.Empty)
        {
            // مانع قطعی امکان‌پذیری: برنامه ساخته نمی‌شود؛ کاربر به گزارش هدایت می‌شود
            TempData["Error"] = "تولید آغاز نشد — مانع قطعی امکان‌پذیری وجود دارد. صفحهٔ تحلیل را ببینید.";
            return RedirectToAction(nameof(Analysis), new { yearId });
        }
        return RedirectToAction(nameof(Status), new { groupId });
    }

    /// <summary>صفحهٔ وضعیت job: پیشرفت مرحله‌محور با poll ساده (SignalR در v1 واگذار شده).</summary>
    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Status(Guid groupId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var plans = await db.TimetablePlans.AsNoTracking()
            .Where(p => p.GroupId == groupId && p.SchoolId == sid && !p.IsDeleted)
            .OrderBy(p => p.ProfileNameFa)
            .Select(p => new TimetablePlanRow
            {
                Id = p.Id, GroupId = p.GroupId, Title = p.Title, ProfileNameFa = p.ProfileNameFa,
                Status = p.Status, YearTitle = p.AcademicYear!.Title,
                ObjectiveValue = p.ObjectiveValue, EntryCount = p.Entries.Count(e => !e.IsDeleted),
                FailureReasonFa = p.FailureReasonFa, CreatedAt = p.CreatedAt,
            })
            .ToListAsync();
        if (plans.Count == 0) return NotFound();
        ViewData["Plans"] = plans;
        ViewData["GroupId"] = groupId;
        return View();
    }

    /// <summary>endpoint پیشرفت برای poll شدن توسط صفحهٔ وضعیت (JSON).</summary>
    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public IActionResult Progress(Guid groupId)
    {
        var sid = SchoolId;
        var progress = jobStore.Get(groupId);
        if (progress is null || progress.SchoolId != sid)
            return Json(new { running = false, stageFa = "—", percent = 0, errorFa = (string?)null });
        return Json(new
        {
            running = progress.IsRunning,
            stageFa = progress.StageFa,
            percent = progress.Percent,
            errorFa = progress.ErrorFa,
        });
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelJob(Guid groupId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var ok = await planning.CancelAsync(groupId, sid.Value);
        TempData[ok ? "Success" : "Error"] = ok ? "اجرای تولید لغو شد." : "اجرای فعالی برای لغو یافت نشد.";
        return RedirectToAction(nameof(Status), new { groupId });
    }

    // ===================== پیش‌نویس / تأیید / انتشار =====================

    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Preview(Guid id, Guid? classroomId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var plan = await db.TimetablePlans.AsNoTracking()
            .Include(p => p.AcademicYear)
            .FirstOrDefaultAsync(p => p.Id == id && p.SchoolId == sid && !p.IsDeleted);
        if (plan is null) return NotFound();

        var entries = await db.TimetablePlanEntries.AsNoTracking()
            .Where(e => e.PlanId == id && !e.IsDeleted)
            .Select(e => new
            {
                e.ClassroomId,
                e.DayOfWeek,
                e.PeriodIndex,
                SubjectName = e.Subject!.Name,
                TeacherName = e.TeacherStaff == null ? null : e.TeacherStaff.FirstName + " " + e.TeacherStaff.LastName,
            })
            .ToListAsync();

        var classroomIds = entries.Select(e => e.ClassroomId).Distinct().ToList();
        var classrooms = await db.Classrooms.AsNoTracking()
            .Where(c => c.SchoolId == sid && classroomIds.Contains(c.Id))
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync();

        var model = new TimetablePlanPreviewViewModel
        {
            Id = plan.Id,
            Title = plan.Title,
            ProfileNameFa = plan.ProfileNameFa,
            Status = plan.Status,
            YearTitle = plan.AcademicYear?.Title ?? "",
            ObjectiveValue = plan.ObjectiveValue,
            BestBound = plan.BestBound,
            SolveDurationSeconds = plan.SolveDurationSeconds,
            FirstSolutionAtSeconds = plan.FirstSolutionAtSeconds,
            SolutionsFound = plan.SolutionsFound,
            FailureReasonFa = plan.FailureReasonFa,
            PublishedAt = plan.PublishedAt,
            PublishedSlotCount = plan.PublishedSlotCount,
            ClassroomOptions = classrooms.Select(c => new SelectListItem(c.Name, c.Id.ToString(), c.Id == classroomId)).ToList(),
            SelectedClassroomId = classroomId is Guid cid && classrooms.Any(c => c.Id == cid)
                ? cid
                : classrooms.FirstOrDefault()?.Id,
        };
        if (model.BestBound is double bb && bb > 0 && model.ObjectiveValue is double ov && ov > 0)
            model.GapPercent = (ov - bb) / ov * 100;

        // شبکهٔ هفتگی هر کلاس: day → period-1 → سلول
        foreach (var c in classrooms)
        {
            var grid = new Dictionary<int, List<PreviewCell>>();
            for (int d = 0; d <= 6; d++)
                grid[d] = Enumerable.Range(0, TimetableRules.MaxPeriods).Select(_ => new PreviewCell()).ToList();
            model.Grids[c.Id] = grid;
        }
        foreach (var e in entries)
        {
            if (e.PeriodIndex is < 1 or > TimetableRules.MaxPeriods) continue;
            if (!model.Grids.TryGetValue(e.ClassroomId, out var grid)) continue;
            var cell = grid[e.DayOfWeek][e.PeriodIndex - 1];
            cell.SubjectName = e.SubjectName;
            cell.TeacherName = e.TeacherName;
        }

        model.SolverNotes = DeserializeList(plan.SolverNotesJson);
        model.Violations = DeserializeViolations(plan.ValidationViolationsJson);
        model.SoftBreakdown = DeserializeSoftMetrics(plan.SoftBreakdownJson);
        return View(model);
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(Guid id)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var ok = await planning.ApproveAsync(id, sid.Value);
        TempData[ok ? "Success" : "Error"] = ok
            ? "برنامه تأیید شد؛ اکنون می‌توانید آن را منتشر کنید."
            : "فقط برنامهٔ «تولید شده»ٔ دارای زنگ قابل تأیید است.";
        return RedirectToAction(nameof(Preview), new { id });
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(Guid id)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var (ok, message) = await planning.PublishAsync(id, sid.Value);
        TempData[ok ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(Preview), new { id });
    }

    // ===================== ورودی‌های موتور =====================

    [HttpGet]
    [HasPermission(Permissions.ScheduleManage)]
    public async Task<IActionResult> Inputs()
    {
        var sid = SchoolId;
        if (sid is null) return View(new PlanningInputsViewModel());

        var model = new PlanningInputsViewModel
        {
            SubjectOptions = await db.Subjects.AsNoTracking()
                .Where(s => s.SchoolId == sid && s.IsActive && !s.IsDeleted)
                .OrderBy(s => s.Name)
                .Select(s => new SelectListItem(s.Name, s.Id.ToString()))
                .ToListAsync(),
        };
        var teachers = await db.StaffMembers.AsNoTracking()
            .Where(t => t.SchoolId == sid && t.IsActive && !t.IsDeleted && t.Position == StaffPosition.Teacher)
            .OrderBy(t => t.FirstName).ThenBy(t => t.LastName)
            .Select(t => new PlanningTeacherRow { Id = t.Id, Name = t.FirstName + " " + t.LastName, MaxTeachingPeriods = t.MaxTeachingPeriods })
            .ToListAsync();

        var quals = await db.TeacherQualifications.AsNoTracking()
            .Where(q => q.SchoolId == sid && !q.IsDeleted)
            .Select(q => new { q.StaffMemberId, q.SubjectId }).ToListAsync();
        foreach (var t in teachers)
        {
            var set = quals.Where(q => q.StaffMemberId == t.Id).Select(q => q.SubjectId).ToHashSet();
            model.Qualifications[t.Id] = set;
            t.QualifiedCount = set.Count;
        }
        var unavails = await db.TeacherAvailabilities.AsNoTracking()
            .Where(a => a.SchoolId == sid && !a.IsDeleted)
            .Select(a => new { a.StaffMemberId, a.DayOfWeek, a.PeriodIndex }).ToListAsync();
        foreach (var t in teachers)
            model.Unavailabilities[t.Id] = unavails
                .Where(a => a.StaffMemberId == t.Id)
                .Select(a => (a.DayOfWeek, a.PeriodIndex)).ToList();
        var prefs = await db.TeacherPreferences.AsNoTracking()
            .Where(p => p.SchoolId == sid && !p.IsDeleted)
            .Select(p => new { p.StaffMemberId, p.SubjectId, p.Weight }).ToListAsync();
        foreach (var t in teachers)
            model.Preferences[t.Id] = prefs.Where(p => p.StaffMemberId == t.Id)
                .GroupBy(p => p.SubjectId).ToDictionary(g => g.Key, g => g.Max(x => x.Weight));

        model.Teachers = teachers;
        return View(model);
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveInputs(PlanningTeacherFormViewModel form)
    {
        var sid = SchoolId;
        if (sid is null) { TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست."; return RedirectToAction(nameof(Inputs)); }
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "ورودی نامعتبر: " + string.Join("؛ ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Inputs));
        }

        var staff = await db.StaffMembers.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.Id == form.StaffId && t.SchoolId == sid && !t.IsDeleted);
        if (staff is null) { TempData["Error"] = "آموزش‌دهنده یافت نشد."; return RedirectToAction(nameof(Inputs)); }

        // ظرفیت تدریس (۰ یا خالی = بازگشت به پیش‌فرض سامانه)
        staff.MaxTeachingPeriods = form.MaxTeachingPeriods is > 0 ? form.MaxTeachingPeriods : null;

        // صلاحیت‌ها: جایگزینی کامل ماتریس صلاحیت این معلم
        var validSubjectIds = await db.Subjects.IgnoreQueryFilters()
            .Where(s => s.SchoolId == sid && s.IsActive && !s.IsDeleted)
            .Select(s => s.Id).ToListAsync();
        var existingQ = await db.TeacherQualifications.IgnoreQueryFilters()
            .Where(q => q.StaffMemberId == staff.Id && !q.IsDeleted).ToListAsync();
        var wanted = form.QualifiedSubjectIds.Where(validSubjectIds.Contains).Distinct().ToHashSet();
        foreach (var q in existingQ.Where(q => !wanted.Contains(q.SubjectId)))
            db.TeacherQualifications.Remove(q);
        foreach (var subjId in wanted.Except(existingQ.Select(q => q.SubjectId)))
            db.TeacherQualifications.Add(new TeacherQualification { SchoolId = sid.Value, StaffMemberId = staff.Id, SubjectId = subjId });

        // زنگ‌های غیرقابل تدریس: «day-period» مثل «2-5»
        var parsed = new HashSet<(int Day, int Period)>();
        foreach (var raw in form.UnavailableSlots)
        {
            var parts = (raw ?? "").Split('-', 2);
            if (parts.Length == 2 && int.TryParse(parts[0], out var day) && int.TryParse(parts[1], out var period)
                && TimetableRules.IsValidDay(day) && TimetableRules.IsValidPeriod(period))
                parsed.Add((day, period));
        }
        var existingA = await db.TeacherAvailabilities.IgnoreQueryFilters()
            .Where(a => a.StaffMemberId == staff.Id && !a.IsDeleted).ToListAsync();
        foreach (var a in existingA.Where(a => !parsed.Contains((a.DayOfWeek, a.PeriodIndex))))
            db.TeacherAvailabilities.Remove(a);
        foreach (var (day, period) in parsed.Except(existingA.Select(a => (a.DayOfWeek, a.PeriodIndex))))
            db.TeacherAvailabilities.Add(new TeacherAvailability { SchoolId = sid.Value, StaffMemberId = staff.Id, DayOfWeek = day, PeriodIndex = period });

        // ترجیحات: وزن ≤۰ یعنی حذف؛ وزن جدید جایگزین/افزوده می‌شود
        var existingP = await db.TeacherPreferences.IgnoreQueryFilters()
            .Where(p => p.StaffMemberId == staff.Id && !p.IsDeleted).ToListAsync();
        foreach (var (subjId, weight) in form.PreferenceWeights)
        {
            if (!validSubjectIds.Contains(subjId)) continue;
            var row = existingP.FirstOrDefault(p => p.SubjectId == subjId);
            if (weight <= 0)
            {
                if (row is not null) db.TeacherPreferences.Remove(row);
            }
            else if (row is null)
                db.TeacherPreferences.Add(new TeacherPreference { SchoolId = sid.Value, StaffMemberId = staff.Id, SubjectId = subjId, Weight = Math.Min(weight, 10) });
            else
                row.Weight = Math.Min(weight, 10);
        }
        foreach (var p in existingP)
            if (db.Entry(p).State != EntityState.Deleted &&
                (!form.PreferenceWeights.TryGetValue(p.SubjectId, out var w) || w <= 0))
                db.TeacherPreferences.Remove(p);

        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(StaffMember), staff.Id.ToString(), AuditAction.Update,
            summaryFa: $"ورودی‌های برنامه‌ریزی «{staff.FirstName} {staff.LastName}» به‌روزرسانی شد.", schoolId: sid);
        TempData["Success"] = "ورودی‌های آموزش‌دهنده ذخیره شد.";
        return RedirectToAction(nameof(Inputs));
    }

    // ===================== کمک‌ها =====================

    private async Task<AcademicYear?> ResolveYearAsync(Guid sid, Guid? yearId)
    {
        var query = db.AcademicYears.IgnoreQueryFilters()
            .Where(y => y.SchoolId == sid && !y.IsDeleted);
        if (yearId is Guid y)
        {
            var year = await query.FirstOrDefaultAsync(x => x.Id == y);
            if (year is not null) return year;
        }
        return await query.OrderByDescending(x => x.IsCurrent).ThenByDescending(x => x.StartJalaliYear).FirstOrDefaultAsync();
    }

    private static List<string> DeserializeList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    private static List<SoftMetricRow> DeserializeSoftMetrics(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            var raw = JsonSerializer.Deserialize<List<SoftMetricDto>>(json);
            return raw?.Select(m => new SoftMetricRow
            {
                NameFa = m.NameFa, Violation = m.Violation, Weight = m.Weight,
                Contribution = m.Violation * m.Weight,
            }).ToList() ?? [];
        }
        catch (JsonException) { return []; }
    }

    private static List<string> DeserializeViolations(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            var raw = JsonSerializer.Deserialize<List<ViolationDto>>(json);
            return raw?.Select(v => $"{v.Code}: {v.MessageFa}").ToList() ?? [];
        }
        catch (JsonException) { return []; }
    }

    private sealed record SoftMetricDto(string NameFa, double Violation, double Weight);
    private sealed record ViolationDto(string Code, string MessageFa, string Details);
}