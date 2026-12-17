using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

/// <summary>
/// مرکز مدیریت برنامه‌ریزی هوشمند (Phase 2 — بخش ۶): وضعیت لحظه‌ای برنامهٔ
/// فعال، تقویم رخدادها، ثبت رخداد، بازبرنامه‌ریزی اضطراری با سه سناریو،
/// مقایسهٔ Side-by-Side پیش از تأیید، انتشار موقت با تاریخ اعتبار و بازگشت.
/// </summary>
[Authorize]
public class EmergencyController(
    SchoolYarDbContext db,
    EmergencyReschedulingService emergency,
    TimetablePlanningService planning,
    TimetableJobStore jobStore,
    IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : null;

    // ===================== مرکز فرماندهی =====================

    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Index(Guid? yearId)
    {
        var sid = SchoolId;
        if (sid is null) return View(new PlanStatusViewModel());

        var years = await db.AcademicYears.AsNoTracking()
            .Where(y => y.SchoolId == sid)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new { y.Id, y.Title, y.IsCurrent })
            .ToListAsync();
        var selected = yearId is Guid y && years.Any(x => x.Id == y)
            ? y
            : years.FirstOrDefault(x => x.IsCurrent)?.Id ?? years.FirstOrDefault()?.Id;

        var model = new PlanStatusViewModel
        {
            SelectedYearId = selected ?? Guid.Empty,
            YearOptions = years.Select(x => new SelectListItem(x.Title, x.Id.ToString(), x.Id == selected)).ToList(),
        };
        if (selected is null) return View(model);

        var basePlan = await db.TimetablePlans.AsNoTracking()
            .Where(p => p.SchoolId == sid && p.AcademicYearId == selected &&
                        p.Status == TimetablePlanStatus.Published && !p.IsDeleted)
            .OrderByDescending(p => p.PublishedAt).FirstOrDefaultAsync();
        model.HasBasePlan = basePlan is not null;
        model.BasePlanTitle = basePlan?.Title ?? string.Empty;
        model.BasePlanId = basePlan?.Id;

        var latestRun = await db.RescheduleRuns.AsNoTracking()
            .Where(r => r.SchoolId == sid && r.AcademicYearId == selected && !r.IsDeleted)
            .OrderByDescending(r => r.CreatedAt).FirstOrDefaultAsync();
        if (latestRun is { Status: RescheduleRunStatus.Published })
        {
            model.EmergencyActive = true;
            model.EmergencyRunId = latestRun.Id;
            model.EmergencyScenarioFa = latestRun.SelectedScenarioFa ?? "—";
            model.EmergencyValidFrom = latestRun.ValidFrom;
            model.EmergencyValidUntil = latestRun.ValidUntil;
        }

        model.OpenEvents = await db.SchoolEvents.AsNoTracking()
            .Where(e => e.SchoolId == sid && !e.IsDeleted &&
                (e.Status == SchoolEventStatus.Open || e.Status == SchoolEventStatus.Acknowledged || e.Status == SchoolEventStatus.InReschedule))
            .OrderByDescending(e => e.StartAt)
            .Select(e => new SchoolEventRow
            {
                Id = e.Id,
                TypeFa = EmergencyReschedulingService.EventFaLabel(e.Type),
                ReasonFa = e.ReasonFa,
                StartAt = e.StartAt,
                EndAt = e.EndAt,
                Status = e.Status,
                StatusFa = StatusFa(e.Status),
                PriorityFa = PriorityFa(e.Priority),
            })
            .ToListAsync();

        model.History = await db.RescheduleRuns.AsNoTracking()
            .Where(r => r.SchoolId == sid && !r.IsDeleted)
            .OrderByDescending(r => r.CreatedAt).Take(30)
            .Select(r => new RunHistoryRow
            {
                Id = r.Id,
                Status = r.Status,
                StatusFa = RunStatusFa(r.Status),
                SelectedScenarioFa = r.SelectedScenarioFa,
                CreatedAt = r.CreatedAt,
                ValidUntil = r.ValidUntil,
                FailureReasonFa = r.FailureReasonFa,
            })
            .ToListAsync();

        // سیاست زنگ خالی + فضاهای فیزیکی + ظرفیت آزاد معلمان
        var policy = await db.SchoolTimetablePolicies.AsNoTracking()
            .FirstOrDefaultAsync(p => p.SchoolId == sid && !p.IsDeleted);
        model.Policy = policy is null ? null : new SchoolTimetablePolicyViewModel
        {
            NoIntermediateGaps = policy.NoIntermediateGaps,
            StartFromFirstPeriod = policy.StartFromFirstPeriod,
            MaxPeriodsPerDay = policy.MaxPeriodsPerDay,
            MinPeriodsPerDay = policy.MinPeriodsPerDay,
            BalancedDailyHours = policy.BalancedDailyHours,
            NoSinglePeriodDays = policy.NoSinglePeriodDays,
            BreakPeriodsCsv = policy.BreakPeriodsCsv,
            SoftGapPenalty = policy.SoftGapPenalty,
            DailyBalancePenalty = policy.DailyBalancePenalty,
            SinglePeriodDayPenalty = policy.SinglePeriodDayPenalty,
        };
        model.Spaces = await db.PhysicalSpaces.AsNoTracking()
            .Where(p => p.SchoolId == sid && !p.IsDeleted && p.IsActive)
            .OrderBy(p => p.Name)
            .Select(p => new SpaceRow { Id = p.Id, Name = p.Name, Type = p.Type, TypeFa = SpaceTypeFa(p.Type), Capacity = p.Capacity })
            .ToListAsync();

        var teachers = await db.StaffMembers.IgnoreQueryFilters()
            .Where(t => t.SchoolId == sid && t.IsActive && !t.IsDeleted && t.Position == StaffPosition.Teacher)
            .Select(t => new { t.Id, t.FirstName, t.LastName, t.MaxTeachingPeriods })
            .ToListAsync();
        var slotCounts = await db.ScheduleSlots.IgnoreQueryFilters()
            .Where(s => s.SchoolId == sid && !s.IsDeleted && s.TeacherStaffId != null)
            .GroupBy(s => s.TeacherStaffId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Id, g => g.Count);
        model.TeacherLoads = teachers
            .Select(t => new TeacherLoadRow
            {
                Id = t.Id,
                Name = t.FirstName + " " + t.LastName,
                CurrentLoad = slotCounts.GetValueOrDefault(t.Id),
                MaxTeachingPeriods = t.MaxTeachingPeriods,
            })
            .OrderByDescending(t => t.CurrentLoad).ToList();
        return View(model);
    }

    // ===================== ثبت و لغو رخداد =====================

    [HttpGet]
    [HasPermission(Permissions.ScheduleManage)]
    public async Task<IActionResult> NewEvent(Guid? yearId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var year = await ResolveYearAsync(sid.Value, yearId);
        var model = new SchoolEventFormViewModel { YearId = year?.Id ?? Guid.Empty };
        if (year is null) return View(model);

        var teachers = await db.StaffMembers.IgnoreQueryFilters()
            .Where(t => t.SchoolId == sid && t.IsActive && !t.IsDeleted && t.Position == StaffPosition.Teacher)
            .OrderBy(t => t.FirstName).ThenBy(t => t.LastName)
            .Select(t => new { t.Id, t.FirstName, t.LastName })
            .ToListAsync();
        model.TeacherOptions = teachers
            .Select(x => new SelectListItem(x.FirstName + " " + x.LastName, x.Id.ToString())).ToList();
        var classrooms = await db.Classrooms.IgnoreQueryFilters()
            .Where(c => c.SchoolId == sid && c.AcademicYearId == year.Id && c.IsActive && !c.IsDeleted)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync();
        model.ClassroomOptions = classrooms
            .Select(x => new SelectListItem(x.Name, x.Id.ToString())).ToList();
        return View(model);
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateEvent(SchoolEventFormViewModel form)
    {
        var sid = SchoolId;
        if (sid is null) { TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست."; return RedirectToAction(nameof(Index)); }
        var year = await db.AcademicYears.IgnoreQueryFilters()
            .FirstOrDefaultAsync(y => y.Id == form.YearId && y.SchoolId == sid && !y.IsDeleted);
        if (year is null) { TempData["Error"] = "سال تحصیلی یافت نشد."; return RedirectToAction(nameof(Index)); }
        if (string.IsNullOrWhiteSpace(form.ReasonFa))
        {
            TempData["Error"] = "علت رخداد را بنویسید.";
            return RedirectToAction(nameof(NewEvent), new { yearId = form.YearId });
        }

        // دامنهٔ لازم بر حسب نوع رخداد: رخداد معلم/تعطیلی کلاس بدون دامنه،
        // همهٔ زنگ‌های برنامهٔ پایه را قفل می‌کند و بازبرنامه‌ریزی را بی‌اثر می‌سازد.
        bool needsTeacher = form.Type is SchoolEventType.TeacherAbsence
            or SchoolEventType.TeacherLate or SchoolEventType.TeacherEarlyLeave;
        bool needsClassroom = form.Type is SchoolEventType.ClassCancellation;
        if (needsTeacher && form.TeacherIds.Count == 0)
        {
            TempData["Error"] = "برای رخدادهای معلم، حداقل یک معلم را از فهرست انتخاب کنید.";
            return RedirectToAction(nameof(NewEvent), new { yearId = form.YearId });
        }
        if (needsClassroom && form.ClassroomIds.Count == 0)
        {
            TempData["Error"] = "برای تعطیلی کلاس، حداقل یک کلاس را از فهرست انتخاب کنید.";
            return RedirectToAction(nameof(NewEvent), new { yearId = form.YearId });
        }

        // ساخت ScopeJson از دامنهٔ انتخاب‌شده
        var scope = new Dictionary<string, object>();
        if (form.TeacherIds.Count > 0) scope["staffIds"] = form.TeacherIds;
        if (form.ClassroomIds.Count > 0) scope["classroomIds"] = form.ClassroomIds;
        if (form.SpaceType is SpaceType st) scope["spaceType"] = st.ToString();
        if (form.PeriodFrom is int pf) scope["periodFrom"] = pf;
        if (form.PeriodTo is int pt) scope["periodTo"] = pt;
        var scopeJson = JsonSerializer.Serialize(scope, new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });

        await emergency.CreateEventAsync(sid.Value, year.Id, form.Type,
            form.StartDate.ToUniversalTime(), form.EndDate?.ToUniversalTime(),
            form.ReasonFa.Trim(), scopeJson, form.Priority, UserId, form.NotesFa);
        TempData["Success"] = "رخداد ثبت شد. اکنون می‌توانید بازبرنامه‌ریزی را آغاز کنید.";
        return RedirectToAction(nameof(Index), new { yearId = year.Id });
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelEvent(Guid id, Guid? yearId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var ok = await emergency.CancelEventAsync(id, sid.Value);
        TempData[ok ? "Success" : "Error"] = ok ? "رخداد لغو شد." : "رخداد قابل لغو نیست.";
        return RedirectToAction(nameof(Index), new { yearId });
    }

    // ===================== بازبرنامه‌ریزی =====================

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> StartReschedule(Guid yearId, List<Guid> eventIds)
    {
        var sid = SchoolId;
        if (sid is null) { TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست."; return RedirectToAction(nameof(Index)); }
        if (eventIds is null || eventIds.Count == 0)
        {
            TempData["Error"] = "حداقل یک رخداد انتخاب کنید.";
            return RedirectToAction(nameof(Index), new { yearId });
        }
        var (runId, error) = await emergency.CreateRunAsync(sid.Value, yearId, eventIds, UserId);
        if (runId == Guid.Empty)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index), new { yearId });
        }
        return RedirectToAction(nameof(RunDetails), new { runId });
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelRun(Guid runId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var ok = await emergency.CancelRunAsync(runId, sid.Value);
        TempData[ok ? "Success" : "Error"] = ok ? "اجرا لغو شد." : "اجرای فعالی برای لغو یافت نشد.";
        return RedirectToAction(nameof(RunDetails), new { runId });
    }

    /// <summary>جزئیات اجرا: دامنهٔ اثر، سه سناریو، مقایسه Side-by-Side، تأیید و انتشار.</summary>
    [HttpGet("Emergency/RunDetails")]
    [HttpGet("Emergency/RunDetails/{runId:guid}")]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> RunDetails(Guid runId, Guid? classroomId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var run = await db.RescheduleRuns.AsNoTracking()
            .Include(r => r.BasePlan)
            .FirstOrDefaultAsync(r => r.Id == runId && r.SchoolId == sid && !r.IsDeleted);
        if (run is null) return NotFound();

        var model = new EmergencyRunDetailsViewModel
        {
            RunId = run.Id,
            Status = run.Status,
            StatusFa = RunStatusFa(run.Status),
            FailureReasonFa = run.FailureReasonFa,
            SelectedScenarioFa = run.SelectedScenarioFa,
            ValidFrom = run.ValidFrom,
            ValidUntil = run.ValidUntil,
            BasePlanTitle = run.BasePlan?.Title ?? string.Empty,
            HasBasePlan = run.BasePlan is not null,
        };

        // دامنهٔ اثر
        if (!string.IsNullOrWhiteSpace(run.ImpactSummaryJson))
        {
            try { model.Impact = JsonSerializer.Deserialize<ImpactSummary>(run.ImpactSummaryJson); }
            catch (JsonException) { /* JSON خراب: نمایش بی‌اثر */ }
        }

        // سناریوها (KPI مشترک + اعتبارسنجی + ممیزی)
        if (!string.IsNullOrWhiteSpace(run.ScenariosJson))
        {
            try
            {
                var scenarios = JsonSerializer.Deserialize<List<EmergencyReschedulingService.ScenarioResult>>(run.ScenariosJson) ?? [];
                model.Scenarios = scenarios.Select(s => new ScenarioKpiRow
                {
                    NameFa = s.NameFa,
                    Kpis = s.Kpis,
                    UncoveredCount = s.Uncovered.Sum(u => u.UncoveredCount),
                    UncoveredDetails = s.Uncovered
                        .Select(u => $"{u.ClassroomName} / {u.SubjectName}: {u.UncoveredCount} زنگ")
                        .ToList(),
                    HasValidSolution = s.HasValidSolution,
                    ValidationViolations = s.ValidationViolations,
                    ValidationMessages = s.ValidationMessages,
                    AuditDiff = s.AuditDiff,
                    AuditWithinTolerance = s.AuditWithinTolerance,
                }).ToList();
            }
            catch (JsonException) { /* JSON خراب: نمایش بی‌اثر */ }
        }

        // کلاس‌های مرتبط با اجرای جاری
        var entryClassroomIds = await db.RescheduleRunEntries.AsNoTracking()
            .Where(e => e.RunId == run.Id && !e.IsDeleted)
            .Select(e => e.ClassroomId).Distinct().ToListAsync();
        var classrooms = await db.Classrooms.AsNoTracking()
            .Where(c => c.SchoolId == sid && entryClassroomIds.Contains(c.Id))
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync();
        model.ClassroomOptions = classrooms.Select(c => new SelectListItem(c.Name, c.Id.ToString(), c.Id == classroomId)).ToList();
        model.SelectedClassroomId = classroomId is Guid cid && classrooms.Any(c => c.Id == cid)
            ? cid
            : classrooms.FirstOrDefault()?.Id;
        return await FillRunGridsAsync(model, run, classrooms.Select(c => (c.Id, c.Name)).ToList());
    }

    private sealed record GridCellRow(Guid ClassroomId, int Day, int Period, string SubjectName, string? TeacherName, RescheduleChangeType? Change);

    private async Task<IActionResult> FillRunGridsAsync(
        EmergencyRunDetailsViewModel model, RescheduleRun run, List<(Guid Id, string Name)> classrooms)
    {
        // شبکهٔ برنامهٔ پایه
        if (run.BasePlan is not null)
        {
            var baseRows = await db.TimetablePlanEntries.AsNoTracking()
                .Where(e => e.PlanId == run.BasePlanId && !e.IsDeleted)
                .Select(e => new GridCellRow(e.ClassroomId, e.DayOfWeek, e.PeriodIndex, e.Subject!.Name,
                    e.TeacherStaff == null ? null : e.TeacherStaff.FirstName + " " + e.TeacherStaff.LastName, null))
                .ToListAsync();
            BuildGrid(model.BaseGrids, classrooms, baseRows);
        }

        // شبکهٔ سناریوی منتخب (یا اولین سناریوی معتبر برای پیش‌نمایش)
        var previewScenario = model.SelectedScenarioFa
            ?? model.Scenarios.FirstOrDefault(s => s.HasValidSolution)?.NameFa
            ?? model.Scenarios.FirstOrDefault()?.NameFa;
        if (previewScenario is string scen)
        {
            var scenRows = await db.RescheduleRunEntries.AsNoTracking()
                .Where(e => e.RunId == run.Id && e.ScenarioFa == scen && !e.IsDeleted)
                .Select(e => new GridCellRow(e.ClassroomId, e.DayOfWeek, e.PeriodIndex, e.Subject!.Name,
                    e.TeacherStaff == null ? null : e.TeacherStaff.FirstName + " " + e.TeacherStaff.LastName, e.ChangeType))
                .ToListAsync();
            BuildGrid(model.ScenarioGrids, classrooms, scenRows);
            model.SolverNotes.Add($"پیش‌نمایش شبکهٔ هفتگی: سناریوی «{scen}» در برابر برنامهٔ پایه.");
        }
        return View(model);
    }

    private static void BuildGrid(
        Dictionary<Guid, Dictionary<int, List<EmergencyPreviewCell>>> grids,
        List<(Guid Id, string Name)> classrooms,
        IEnumerable<GridCellRow> cells)
    {
        foreach (var c in classrooms)
        {
            var grid = new Dictionary<int, List<EmergencyPreviewCell>>();
            for (int d = 0; d <= 6; d++)
                grid[d] = Enumerable.Range(0, TimetableRules.MaxPeriods).Select(_ => new EmergencyPreviewCell()).ToList();
            grids[c.Id] = grid;
        }
        foreach (var cell in cells)
        {
            if (cell.Period is < 1 or > TimetableRules.MaxPeriods) continue;
            if (!grids.TryGetValue(cell.ClassroomId, out var grid)) continue;
            var target = grid[cell.Day][cell.Period - 1];
            target.HasSlot = true;
            target.SubjectName = cell.SubjectName;
            target.TeacherName = cell.TeacherName;
            if (cell.Change is RescheduleChangeType change) target.ChangeType = change;
        }
    }

    /// <summary>endpoint پیشرفت برای poll شدن (JSON).</summary>
    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public IActionResult RunProgress(Guid runId)
    {
        var sid = SchoolId;
        var progress = jobStore.Get(runId);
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

    // ===================== تأیید، انتشار موقت و بازگشت =====================

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PublishScenario(Guid runId, string scenarioFa, DateTime validUntilUtc, bool acknowledgeUncovered)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var (ok, message) = await emergency.PublishEmergencyAsync(
            runId, sid.Value, scenarioFa, validUntilUtc.ToUniversalTime(), acknowledgeUncovered, UserId);
        TempData[ok ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(RunDetails), new { runId });
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RestoreBase(Guid runId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var (ok, message) = await emergency.RestoreBaseAsync(runId, sid.Value);
        TempData[ok ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(Index));
    }

    // ===================== کمک‌ها =====================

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

    internal static string StatusFa(SchoolEventStatus status) => status switch
    {
        SchoolEventStatus.Open => "باز",
        SchoolEventStatus.Acknowledged => "دیده شد",
        SchoolEventStatus.InReschedule => "در بازبرنامه‌ریزی",
        SchoolEventStatus.Resolved => "حل شد",
        SchoolEventStatus.Cancelled => "لغوشده",
        SchoolEventStatus.Expired => "منقضی",
        _ => status.ToString(),
    };

    internal static string PriorityFa(SchoolEventPriority p) => p switch
    {
        SchoolEventPriority.Low => "کم",
        SchoolEventPriority.Normal => "عادی",
        SchoolEventPriority.High => "زیاد",
        SchoolEventPriority.Critical => "بحرانی",
        _ => p.ToString(),
    };

    internal static string RunStatusFa(RescheduleRunStatus status) => status switch
    {
        RescheduleRunStatus.Queued => "در صف",
        RescheduleRunStatus.Solving => "در حال حل",
        RescheduleRunStatus.Completed => "تکمیل‌شده (آمادهٔ تأیید)",
        RescheduleRunStatus.Failed => "ناموفق",
        RescheduleRunStatus.Cancelled => "لغوشده",
        RescheduleRunStatus.Published => "منتشرشده (اضطراری)",
        RescheduleRunStatus.RolledBack => "بازگشت به پایه",
        RescheduleRunStatus.Expired => "پایان اعتبار",
        _ => status.ToString(),
    };

    internal static string SpaceTypeFa(SpaceType t) => t switch
    {
        SpaceType.General => "عمومی",
        SpaceType.Lab => "آزمایشگاه",
        SpaceType.Workshop => "کارگاه",
        SpaceType.Gym => "سالن ورزش",
        _ => t.ToString(),
    };
}

// View-local aliases keep the Razor file readable.