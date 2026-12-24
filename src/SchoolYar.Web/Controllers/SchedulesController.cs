using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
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
public class SchedulesController(SchoolYarDbContext db, IAuditService auditService, ICalendarSyncService calendarSync) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Index(Guid? classroomId)
    {
        var sid = SchoolId;
        ViewData["Classrooms"] = await db.Classrooms.AsNoTracking()
            .Where(c => c.SchoolId == sid)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new SelectListItem(c.Name, c.Id.ToString(), c.Id == classroomId))
            .ToListAsync();
        ViewData["SelectedClassroomId"] = classroomId;

        var grid = new Dictionary<int, List<ScheduleCellViewModel>>();
        for (int d = 0; d <= 6; d++)
            grid[d] = Enumerable.Range(0, TimetableRules.MaxPeriods)
                .Select(_ => new ScheduleCellViewModel()).ToList();

        if (sid is not null && classroomId is Guid cid)
        {
            var slots = await db.ScheduleSlots.AsNoTracking()
                .Where(s => s.SchoolId == sid && s.ClassroomId == cid)
                .Include(s => s.Subject).Include(s => s.TeacherStaff)
                .ToListAsync();
            foreach (var slot in slots)
            {
                if (slot.PeriodIndex < 1 || slot.PeriodIndex > TimetableRules.MaxPeriods) continue;
                grid[slot.DayOfWeek][slot.PeriodIndex - 1] = new ScheduleCellViewModel
                {
                    SlotId = slot.Id,
                    SubjectName = slot.Subject.Name,
                    TeacherName = slot.TeacherStaff == null ? null : slot.TeacherStaff.FirstName + " " + slot.TeacherStaff.LastName,
                    Room = slot.Room,
                };
            }
        }
        return View(grid);
    }

    [HttpGet]
    [HasPermission(Permissions.ScheduleManage)]
    public async Task<IActionResult> Create(Guid? classroomId, int? day, int? period)
    {
        var model = await BuildSlotFormAsync(null);
        if (classroomId is Guid c) model.ClassroomId = c;
        if (day is int d) model.DayOfWeek = d;
        if (period is int p) model.PeriodIndex = p;
        return View("Form", model);
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ScheduleSlotFormViewModel model)
    {
        if (SchoolId is null) { TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست."; return RedirectToAction(nameof(Index)); }
        if (!ModelState.IsValid) return View("Form", await BuildSlotFormAsync(null, model));
        var sid = SchoolId.Value;
        var candidate = new ScheduleSlot
        {
            SchoolId = sid,
            ClassroomId = model.ClassroomId,
            SubjectId = model.SubjectId,
            TeacherStaffId = model.TeacherStaffId,
            DayOfWeek = model.DayOfWeek,
            PeriodIndex = model.PeriodIndex,
            Room = string.IsNullOrWhiteSpace(model.Room) ? null : model.Room.Trim(),
        };
        var existing = await db.ScheduleSlots.Where(s => s.SchoolId == sid).ToListAsync();
        if (TimetableRules.ClassConflicts(existing, candidate).Any())
        {
            ModelState.AddModelError(string.Empty, "این کلاس در این روز و زنگدرس دیگری دارد.");
            return View("Form", await BuildSlotFormAsync(null, model));
        }
        if (TimetableRules.TeacherConflicts(existing, candidate).Any())
        {
            ModelState.AddModelError(string.Empty, "این آموزش‌دهنده در این روز و زنگ، در کلاس دیگری مشغول تدریس است.");
            return View("Form", await BuildSlotFormAsync(null, model));
        }
        db.ScheduleSlots.Add(candidate);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(ScheduleSlot), candidate.Id.ToString(), AuditAction.Create,
            summaryFa: "زنگ برنامه برای کلاس ثبت شد.");
        TempData["Success"] = "زنگ برنامه ثبت شد.";
        return RedirectToAction(nameof(Index), new { classroomId = model.ClassroomId });
    }
    [HttpGet]
    [HasPermission(Permissions.ScheduleManage)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var slot = await db.ScheduleSlots.FirstOrDefaultAsync(s => s.Id == id);
        if (slot is null) return NotFound();
        return View("Form", await BuildSlotFormAsync(slot));
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, ScheduleSlotFormViewModel model)
    {
        if (id != model.Id) return NotFound();
        if (!ModelState.IsValid) return View("Form", await BuildSlotFormAsync(null, model));
        var slot = await db.ScheduleSlots.FirstOrDefaultAsync(s => s.Id == id);
        if (slot is null) return NotFound();
        var before = new { slot.ClassroomId, slot.SubjectId, slot.TeacherStaffId, slot.DayOfWeek, slot.PeriodIndex, slot.Room };
        slot.ClassroomId = model.ClassroomId;
        slot.SubjectId = model.SubjectId;
        slot.TeacherStaffId = model.TeacherStaffId;
        slot.DayOfWeek = model.DayOfWeek;
        slot.PeriodIndex = model.PeriodIndex;
        slot.Room = string.IsNullOrWhiteSpace(model.Room) ? null : model.Room.Trim();
        var existing = await db.ScheduleSlots.Where(s => s.SchoolId == slot.SchoolId).ToListAsync();
        if (TimetableRules.ClassConflicts(existing, slot).Any() || TimetableRules.TeacherConflicts(existing, slot).Any())
        {
            ModelState.AddModelError(string.Empty, "تداخل برنامه (کلاس یا آموزش‌دهنده) در این روز و زنگ وجود دارد.");
            return View("Form", await BuildSlotFormAsync(slot, model));
        }
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(ScheduleSlot), id.ToString(), AuditAction.Update,
            AuditService.Diff(before, new { slot.ClassroomId, slot.SubjectId, slot.TeacherStaffId, slot.DayOfWeek, slot.PeriodIndex, slot.Room }),
            summaryFa: "زنگ برنامه ویرایش شد.");
        TempData["Success"] = "تغییرات زنگ برنامه ذخیره شد.";
        return RedirectToAction(nameof(Index), new { classroomId = slot.ClassroomId });
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, Guid? classroomId)
    {
        var slot = await db.ScheduleSlots.FirstOrDefaultAsync(s => s.Id == id);
        if (slot is null) return NotFound();
        var back = classroomId ?? slot.ClassroomId;
        db.ScheduleSlots.Remove(slot);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(ScheduleSlot), id.ToString(), AuditAction.SoftDelete,
            summaryFa: "زنگ برنامه حذف شد.");
        TempData["Success"] = "زنگ برنامه حذف شد.";
        return RedirectToAction(nameof(Index), new { classroomId = back });
    }

    // ===================== OR-06 TASK 03: ساعت‌بندی واقعی روز آموزشی (زنگ‌ها) =====================

    [HttpGet]
    [HasPermission(Permissions.ScheduleManage)]
    public async Task<IActionResult> Bells(Guid? yearId, int? dayOfWeek, Guid? overrideId)
    {
        var model = await BuildBellFormAsync(yearId, dayOfWeek, overrideId);
        // OR-07.2 TASK 07 (مورد ۶): هشدار «زنگ‌های برنامهٔ هفتگی که در الگوی روزانهٔ خود ساعت تعریف‌شده ندارند»
        // روز/زنگ‌هایی که در ScheduleSlots وجود دارند اما در SchoolBellPeriods (پیش‌فرض یا اختصاصی همان روز) نیستند.
        if (SchoolId is Guid sid)
        {
            var slots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.SchoolId == sid && !s.IsDeleted)
                .Select(s => new { s.DayOfWeek, s.PeriodIndex }).ToListAsync();
            var bells = await db.SchoolBellPeriods.IgnoreQueryFilters().AsNoTracking()
                .Where(b => b.SchoolId == sid && !b.IsDeleted && b.IsActive && b.Kind == BellPeriodKind.Lesson)
                .Select(b => new { b.DayOfWeek, b.PeriodIndex }).ToListAsync();
            var missing = slots
                .Where(s => !bells.Any(b => b.PeriodIndex == s.PeriodIndex && (b.DayOfWeek == null || b.DayOfWeek == s.DayOfWeek)))
                .GroupBy(s => new { s.DayOfWeek, s.PeriodIndex })
                .Select(g => new MissingBellRow { DayFa = BellPeriodKindFa.DayFa(g.Key.DayOfWeek), PeriodIndex = g.Key.PeriodIndex, Count = g.Count() })
                .OrderBy(x => x.DayFa).ThenBy(x => x.PeriodIndex).ToList();
            ViewData["MissingBellPeriods"] = missing;
        }
        return View(model);
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Bells(BellScheduleFormViewModel model)
    {
        var sid = SchoolId;
        if (sid is null)
        {
            TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست.";
            return RedirectToAction(nameof(Index));
        }

        // اعتبارسنجی استثنای تاریخ‌محور (در صورت ارسال overrideId)
        if (model.OverrideId is Guid oidCheck)
        {
            var ovr = await db.SchoolBellScheduleOverrides
                .FirstOrDefaultAsync(o => o.Id == oidCheck && o.SchoolId == sid.Value && !o.IsDeleted);
            if (ovr is null)
            {
                TempData["Error"] = "الگوی استثنای انتخاب‌شده یافت نشد.";
                return RedirectToAction(nameof(Bells));
            }
            if (ovr.Kind == BellScheduleOverrideKind.Holiday)
            {
                ModelState.AddModelError(string.Empty,
                    "برای «روز تعطیل» ساعتی تعریف نمی‌شود؛ اگر می‌خواهید ساعت‌ها تغییر کند، نوع استثنا را «برنامهٔ امتحانات» یا «تغییر موقت» بگذارید.");
            }
        }

        // تبدیل و اعتبارسنجی ردیف‌های ورودی
        var parsed = new List<BellScheduleRules.Row>();
        foreach (var r in model.Rows ?? [])
        {
            if (string.IsNullOrWhiteSpace(r.Title) && string.IsNullOrWhiteSpace(r.Start) && string.IsNullOrWhiteSpace(r.End))
                continue; // ردیف خالی نادیده گرفته می‌شود

            var kind = (BellPeriodKind)r.Kind;
            var title = (r.Title ?? string.Empty).Trim();
            if (!TryParseClock(r.Start, out var start) || !TryParseClock(r.End, out var end))
            {
                ModelState.AddModelError(string.Empty,
                    $"ردیف «{(string.IsNullOrWhiteSpace(title) ? r.OrderIndex.ToString() : title)}»: قالب ساعت نامعتبر است (نمونهٔ صحیح: 07:30).");
                continue;
            }
            parsed.Add(new BellScheduleRules.Row(r.OrderIndex, kind == BellPeriodKind.Lesson ? r.PeriodIndex : null,
                kind, start, end, title));
        }

        var errors = BellScheduleRules.Validate(parsed);
        if (errors.Count > 0 || !ModelState.IsValid)
        {
            foreach (var e in errors) ModelState.AddModelError(string.Empty, e);
            var form = await BuildBellFormAsync(model.YearId, model.DayOfWeek);
            form.Rows = model.Rows ?? [];
            form.ErrorFa = errors.Count > 0 ? string.Join(" ", errors) : null;
            return View(form);
        }

        // جای‌گذاری مجموعهٔ جدید در همان دامنه (سال/روز عادی یا استثنا): حذف منطقی مجموعهٔ قبلی + افزودن ردیف‌های تازه
        var oldQuery = db.SchoolBellPeriods.Where(p => p.SchoolId == sid.Value);
        if (model.OverrideId is Guid oidScope)
            oldQuery = oldQuery.Where(p => p.OverrideId == oidScope);
        else
            oldQuery = oldQuery.Where(p => p.OverrideId == null
                                           && p.AcademicYearId == model.YearId
                                           && p.DayOfWeek == model.DayOfWeek);
        var old = await oldQuery.ToListAsync();
        foreach (var o in old) o.IsDeleted = true;

        int idx = 0;
        foreach (var row in parsed.OrderBy(r => r.Start))
        {
            idx++;
            db.SchoolBellPeriods.Add(new SchoolBellPeriod
            {
                SchoolId = sid.Value,
                OverrideId = model.OverrideId,
                AcademicYearId = model.OverrideId is null ? model.YearId : null,
                DayOfWeek = model.OverrideId is null ? model.DayOfWeek : null,
                OrderIndex = idx,
                PeriodIndex = row.Kind == BellPeriodKind.Lesson ? row.PeriodIndex : null,
                Kind = row.Kind,
                Title = row.Title,
                StartTime = row.Start,
                EndTime = row.End,
                IsActive = true,
            });
        }

        await db.SaveChangesAsync();

        var scopeFa = model.OverrideId is null
            ? $"ساعت‌بندی روز آموزشی ({BellPeriodKindFa.DayFa(model.DayOfWeek)})"
            : "ساعت‌بندی الگوی استثنا";
        await auditService.LogAsync(nameof(SchoolBellPeriod), sid.Value.ToString(), AuditAction.Update,
            summaryFa: $"{scopeFa} با {parsed.Count} ردیف ذخیره شد.");
        TempData["Success"] = "ساعت‌بندی ذخیره شد.";
        return RedirectToAction(nameof(Bells), new { yearId = model.YearId, dayOfWeek = model.DayOfWeek, overrideId = model.OverrideId });
    }

    /// <summary>افزودن یا ویرایش استثنای تاریخ‌محور (تعطیلی/امتحانات/تغییر موقت) — OR-06 TASK 03.</summary>
    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveOverride(BellScheduleOverrideInput input)
    {
        var sid = SchoolId;
        if (sid is null)
        {
            TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست.";
            return RedirectToAction(nameof(Bells));
        }

        var title = (input.Title ?? string.Empty).Trim();
        if (!PersianDateHelper.TryResolveCalendarDay(input.FromJalali, out var fromDay))
            ModelState.AddModelError(string.Empty, "تاریخ شروع نامعتبر است (نمونهٔ صحیح: 1405/10/12).");
        var toText = string.IsNullOrWhiteSpace(input.ToJalali) ? input.FromJalali : input.ToJalali;
        if (!PersianDateHelper.TryResolveCalendarDay(toText, out var toDay))
            ModelState.AddModelError(string.Empty, "تاریخ پایان نامعتبر است (نمونهٔ صحیح: 1405/10/14).");

        var kind = (BellScheduleOverrideKind)input.Kind;
        if (!Enum.IsDefined(typeof(BellScheduleOverrideKind), kind))
            ModelState.AddModelError(string.Empty, "نوع استثنا نامعتبر است.");

        foreach (var e in BellScheduleOverrideRules.Validate(title, fromDay, toDay))
            ModelState.AddModelError(string.Empty, e);

        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Bells));
        }

        SchoolBellScheduleOverride entity;
        if (input.Id is Guid updId)
        {
            var found = await db.SchoolBellScheduleOverrides
                .FirstOrDefaultAsync(o => o.Id == updId && o.SchoolId == sid.Value && !o.IsDeleted);
            if (found is null)
            {
                TempData["Error"] = "استثنای موردنظر یافت نشد.";
                return RedirectToAction(nameof(Bells));
            }
            entity = found;
        }
        else
        {
            entity = new SchoolBellScheduleOverride { SchoolId = sid.Value };
            db.SchoolBellScheduleOverrides.Add(entity);
        }

        entity.Title = title;
        entity.Kind = kind;
        entity.FromDate = fromDay.Date;
        entity.ToDate = toDay.Date;
        entity.Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        entity.IsActive = input.IsActive;

        await db.SaveChangesAsync();
        // OR-06 TASK 03: انعکاس استثنا در تقویم مدرسه (ایجاد/به‌روزرسانی همان رویداد؛ بدون تکرار)
        await calendarSync.SyncBellOverrideAsync(sid.Value, entity.Id, entity.Title, entity.Kind,
            entity.FromDate, entity.ToDate, entity.IsActive);
        await auditService.LogAsync(nameof(SchoolBellScheduleOverride), entity.Id.ToString(),
            input.Id is null ? AuditAction.Create : AuditAction.Update,
            summaryFa: $"استثنای ساعت‌بندی «{entity.Title}» ({BellScheduleOverrideKindFa.ToFa(entity.Kind)}) از {PersianDateHelper.ToJalaliString(entity.FromDate)} تا {PersianDateHelper.ToJalaliString(entity.ToDate)} ثبت شد.");
        TempData["Success"] = "استثنای ساعت‌بندی ذخیره شد.";
        return RedirectToAction(nameof(Bells));
    }

    /// <summary>غیرفعال‌سازی استثنای تاریخ‌محور (با حفظ سابقه و ردیف‌ها).</summary>
    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DisableOverride(Guid id)
    {
        var sid = SchoolId;
        if (sid is null) return Forbid();

        var entity = await db.SchoolBellScheduleOverrides
            .FirstOrDefaultAsync(o => o.Id == id && o.SchoolId == sid.Value && !o.IsDeleted);
        if (entity is null)
        {
            TempData["Error"] = "استثنای موردنظر یافت نشد.";
            return RedirectToAction(nameof(Bells));
        }

        entity.IsActive = false;
        await db.SaveChangesAsync();
        // OR-06 TASK 03: لغو رویداد تقویم مرتبط با استثنای غیرفعال‌شده
        await calendarSync.SyncBellOverrideAsync(sid.Value, entity.Id, entity.Title, entity.Kind,
            entity.FromDate, entity.ToDate, false);
        await auditService.LogAsync(nameof(SchoolBellScheduleOverride), entity.Id.ToString(), AuditAction.Update,
            summaryFa: $"استثنای ساعت‌بندی «{entity.Title}» غیرفعال شد.");
        TempData["Success"] = "استثنای ساعت‌بندی غیرفعال شد.";
        return RedirectToAction(nameof(Bells));
    }

    /// <summary>
    /// ویزارد اولیه: ایجاد الگوی پیشنهادی ساعت‌بندی (۶ زنگ ۴۵ دقیقه‌ای با تفریح ۲۰ دقیقه‌ای پس از زنگ ۴)
    /// — OR-06.1 TASK 03. فقط وقتی هیچ ردیفی در آن دامنه وجود ندارد؛ هرگز الگوی موجود را بازنویسی نمی‌کند.
    /// </summary>
    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSuggestedPattern(Guid? yearId, int? dayOfWeek)
    {
        var sid = SchoolId;
        if (sid is null)
        {
            TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست.";
            return RedirectToAction(nameof(Bells));
        }

        var exists = await db.SchoolBellPeriods.AnyAsync(p => p.SchoolId == sid.Value
            && p.OverrideId == null && !p.IsDeleted
            && p.AcademicYearId == yearId && p.DayOfWeek == dayOfWeek);
        if (exists)
        {
            TempData["Error"] = "برای این دامنه از قبل ساعت‌بندی تعریف شده است؛ الگوی پیشنهادی فقط برای دامنهٔ خالی ساخته می‌شود.";
            return RedirectToAction(nameof(Bells), new { yearId, dayOfWeek });
        }

        // ۰۷:۳۰ شروع · ۴ زنگ ۴۵ دقیقه‌ای · تفریح ۲۰ دقیقه‌ای · ۲ زنگ ۴۵ دقیقه‌ای
        const int startMinutes = 7 * 60 + 30;
        const int lessonMinutes = 45;
        const int breakAfter = 4;
        const int breakMinutes = 20;
        var titles = new[] { "زنگ اول", "زنگ دوم", "زنگ سوم", "زنگ چهارم", "زنگ پنجم", "زنگ ششم", "زنگ هفتم", "زنگ هشتم" };
        var rows = new List<SchoolBellPeriod>();
        int cursor = startMinutes, order = 0;
        for (int p = 1; p <= 6; p++)
        {
            if (p == breakAfter + 1) cursor += breakMinutes;
            var st = TimeSpan.FromMinutes(cursor);
            var en = st.Add(TimeSpan.FromMinutes(lessonMinutes));
            rows.Add(new SchoolBellPeriod
            {
                SchoolId = sid.Value,
                AcademicYearId = yearId,
                DayOfWeek = dayOfWeek,
                OrderIndex = ++order,
                PeriodIndex = p,
                Kind = BellPeriodKind.Lesson,
                Title = titles[p - 1],
                StartTime = st,
                EndTime = en,
                IsActive = true,
            });
            cursor += lessonMinutes;
            if (p == breakAfter)
            {
                rows.Add(new SchoolBellPeriod
                {
                    SchoolId = sid.Value,
                    AcademicYearId = yearId,
                    DayOfWeek = dayOfWeek,
                    OrderIndex = ++order,
                    PeriodIndex = null,
                    Kind = BellPeriodKind.Break,
                    Title = "زنگ تفریح",
                    StartTime = TimeSpan.FromMinutes(cursor),
                    EndTime = TimeSpan.FromMinutes(cursor + breakMinutes),
                    IsActive = true,
                });
                // تفریح پس از زنگ ۴: پایان آن = شروع زنگ ۵ (در تکرار بعدی cursor += breakMinutes اعمال می‌شود)
            }
        }

        db.SchoolBellPeriods.AddRange(rows);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(SchoolBellPeriod), sid.Value.ToString(), AuditAction.Create,
            summaryFa: $"الگوی پیشنهادی ساعت‌بندی ({BellPeriodKindFa.DayFa(dayOfWeek)}) با {rows.Count} ردیف ساخته شد.");
        TempData["Success"] = "الگوی پیشنهادی ساخته شد؛ می‌توانید ساعت‌ها را ویرایش کنید.";
        return RedirectToAction(nameof(Bells), new { yearId, dayOfWeek });
    }

    /// <summary>
    /// OR-06.1 TASK 03: کپی الگوی ساعت‌بندی از یک روز به روزهای دیگر و/یا سال تحصیلی دیگر.
    /// دامنه‌های دارای ردیف هرگز بازنویسی نمی‌شوند (فقط دامنه‌های خالی پر می‌شوند).
    /// </summary>
    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CopyBells(Guid? fromYearId, int? fromDayOfWeek, Guid? toYearId, int[]? toDays)
    {
        var sid = SchoolId;
        if (sid is null)
        {
            TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست.";
            return RedirectToAction(nameof(Bells));
        }

        var srcQuery = db.SchoolBellPeriods
            .Where(p => p.SchoolId == sid.Value && p.OverrideId == null && !p.IsDeleted && p.IsActive
                        && p.AcademicYearId == fromYearId && p.DayOfWeek == fromDayOfWeek);
        var source = await srcQuery.OrderBy(p => p.OrderIndex).ThenBy(p => p.StartTime).ToListAsync();
        if (source.Count == 0)
        {
            TempData["Error"] = "الگوی مبدأ خالی است؛ ابتدا برای روز مبدأ ساعت‌بندی تعریف یا کپی کنید.";
            return RedirectToAction(nameof(Bells), new { yearId = fromYearId, dayOfWeek = fromDayOfWeek });
        }

        var targets = (toDays ?? []).Where(d => d >= 0 && d <= 6).Distinct().ToList();
        if (targets.Count == 0)
        {
            TempData["Error"] = "حداقل یک روز مقصد را انتخاب کنید.";
            return RedirectToAction(nameof(Bells), new { yearId = fromYearId, dayOfWeek = fromDayOfWeek });
        }

        int copied = 0, skipped = 0;
        foreach (var day in targets)
        {
            if (day == fromDayOfWeek && toYearId == fromYearId)
            {
                skipped++;
                continue;
            }
            var exists = await db.SchoolBellPeriods.AnyAsync(p => p.SchoolId == sid.Value && p.OverrideId == null
                && !p.IsDeleted && p.IsActive && p.AcademicYearId == toYearId && p.DayOfWeek == day);
            if (exists) { skipped++; continue; }

            foreach (var s in source)
            {
                db.SchoolBellPeriods.Add(new SchoolBellPeriod
                {
                    SchoolId = sid.Value,
                    AcademicYearId = toYearId,
                    DayOfWeek = day,
                    OrderIndex = s.OrderIndex,
                    PeriodIndex = s.PeriodIndex,
                    Kind = s.Kind,
                    Title = s.Title,
                    StartTime = s.StartTime,
                    EndTime = s.EndTime,
                    IsActive = true,
                });
            }
            copied++;
        }

        if (copied > 0)
        {
            await db.SaveChangesAsync();
            await auditService.LogAsync(nameof(SchoolBellPeriod), sid.Value.ToString(), AuditAction.Create,
                summaryFa: $"کپی الگوی ساعت‌بندی از «{BellPeriodKindFa.DayFa(fromDayOfWeek)}» به {copied} روز (سال مقصد: {(toYearId is null ? "همهٔ سال‌ها" : "سال انتخاب‌شده")}).");
        }

        TempData["Success"] = skipped > 0
            ? $"الگو به {copied} روز کپی شد؛ {skipped} دامنه از قبل ساعت‌بندی داشتند و بازنویسی نشدند."
            : $"الگو به {copied} روز کپی شد.";
        return RedirectToAction(nameof(Bells), new { yearId = toYearId ?? fromYearId, dayOfWeek = targets[0] });
    }

    /// <summary>پارس ساعت «HH:mm» با پذیرش ارقام فارسی/عربی (OR-06 TASK 03).</summary>
    private static bool TryParseClock(string? raw, out TimeSpan value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var text = PersianSearchNormalizer.NormalizeDigits(raw.Trim()).Replace('٫', ':').Replace('.', ':');
        return TimeSpan.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out value)
               && value >= TimeSpan.Zero && value <= TimeSpan.FromHours(24);
    }

    private async Task<BellScheduleFormViewModel> BuildBellFormAsync(Guid? yearId, int? dayOfWeek, Guid? overrideId = null)
    {
        var sid = SchoolId;
        var model = new BellScheduleFormViewModel { YearId = yearId, DayOfWeek = dayOfWeek, OverrideId = overrideId };
        model.Days = [new SelectListItem("همهٔ روزها", "", dayOfWeek is null)];
        for (int d = 0; d <= 5; d++)
            model.Days.Add(new SelectListItem(BellPeriodKindFa.DayFa(d), d.ToString(), dayOfWeek == d));
        if (sid is null) return model;

        model.Years = await db.AcademicYears.AsNoTracking()
            .Where(y => y.SchoolId == sid)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new SelectListItem(y.Title, y.Id.ToString(), yearId == y.Id))
            .ToListAsync();

        model.Overrides = await db.SchoolBellScheduleOverrides.AsNoTracking()
            .Where(o => o.SchoolId == sid && !o.IsDeleted)
            .OrderByDescending(o => o.FromDate)
            .ToListAsync();

        List<SchoolBellPeriod> rows;
        if (overrideId is Guid oid)
        {
            var ovr = model.Overrides.FirstOrDefault(o => o.Id == oid);
            model.OverrideTitleFa = ovr?.Title;
            model.OverrideIsHoliday = ovr?.Kind == BellScheduleOverrideKind.Holiday;
            rows = await db.SchoolBellPeriods.AsNoTracking()
                .Where(p => p.SchoolId == sid && p.OverrideId == oid && !p.IsDeleted && p.IsActive)
                .OrderBy(p => p.StartTime).ThenBy(p => p.OrderIndex)
                .ToListAsync();
        }
        else
        {
            var q = db.SchoolBellPeriods.AsNoTracking()
                .Where(p => p.SchoolId == sid && p.OverrideId == null && !p.IsDeleted && p.IsActive);
            q = dayOfWeek is null ? q.Where(p => p.DayOfWeek == null) : q.Where(p => p.DayOfWeek == dayOfWeek);
            q = yearId is null ? q.Where(p => p.AcademicYearId == null) : q.Where(p => p.AcademicYearId == yearId);
            rows = await q.OrderBy(p => p.StartTime).ThenBy(p => p.OrderIndex).ToListAsync();
        }

        model.Existing = rows;
        model.HasOwnRows = rows.Count > 0;

        // OR-06.1 TASK 03: شفاف‌سازی منبع الگوی مؤثر و اولویت لایه‌ها
        if (overrideId is not null)
        {
            model.EffectiveSourceFa = rows.Count > 0
                ? $"الگوی استثنای تاریخ‌محور «{model.OverrideTitleFa}» (بالاترین اولویت)"
                : "این استثنا هنوز ساعت‌بندی اختصاصی ندارد؛ در روزهای این استثنا الگوی عادی مدرسه اعمال می‌شود.";
        }
        else if (rows.Count > 0)
        {
            model.EffectiveSourceFa = (yearId, dayOfWeek) switch
            {
                (not null, not null) => "الگوی سال و روز انتخاب‌شده (بالاترین اولویت پس از استثناها)",
                (not null, null) => "الگوی سال انتخاب‌شده برای همهٔ روزها",
                (null, not null) => "الگوی عمومی (همهٔ سال‌ها) برای روز انتخاب‌شده",
                _ => "الگوی پیش‌فرض عمومی (همهٔ سال‌ها و همهٔ روزها)"
            };
        }
        else
        {
            // نبود ردیف در این دامنه ⇒ بدانیم لایهٔ بالاتر کدام است
            var fallback = await db.SchoolBellPeriods.AsNoTracking()
                .Where(p => p.SchoolId == sid && p.OverrideId == null && !p.IsDeleted && p.IsActive)
                .Select(p => new { p.AcademicYearId, p.DayOfWeek })
                .ToListAsync();
            bool hasYearDay = fallback.Any(f => f.AcademicYearId == yearId && f.DayOfWeek == dayOfWeek);
            bool hasYear = fallback.Any(f => f.AcademicYearId == yearId && f.DayOfWeek == null);
            bool hasDay = fallback.Any(f => f.AcademicYearId == null && f.DayOfWeek == dayOfWeek);
            bool hasDefault = fallback.Any(f => f.AcademicYearId == null && f.DayOfWeek == null);
            model.EffectiveSourceFa = hasYearDay ? "در این دامنه الگویی تعریف نشده است؛ الگوی «سال و روز» بالاتر اعمال می‌شود."
                : hasYear ? "در این دامنه الگویی تعریف نشده است؛ الگوی «سال انتخاب‌شده برای همهٔ روزها» اعمال می‌شود."
                : hasDay ? "در این دامنه الگویی تعریف نشده است؛ الگوی «عمومی برای روز انتخاب‌شده» اعمال می‌شود."
                : hasDefault ? "در این دامنه الگویی تعریف نشده است؛ الگوی «پیش‌فرض عمومی» اعمال می‌شود."
                : "هنوز هیچ ساعت‌بندی در مدرسه تعریف نشده است؛ می‌توانید با دکمهٔ «ایجاد الگوی پیشنهادی» شروع کنید.";
        }

        model.Rows = rows.Select((r, i) => new BellScheduleRowInput
        {
            OrderIndex = i + 1,
            PeriodIndex = r.PeriodIndex,
            Kind = (int)r.Kind,
            Title = r.Title,
            Start = $"{r.StartTime.Hours:00}:{r.StartTime.Minutes:00}",
            End = $"{r.EndTime.Hours:00}:{r.EndTime.Minutes:00}",
        }).ToList();
        return model;
    }

    private async Task<ScheduleSlotFormViewModel> BuildSlotFormAsync(ScheduleSlot? slot, ScheduleSlotFormViewModel? submitted = null)
    {
        var sid = SchoolId;
        var model = submitted ?? new ScheduleSlotFormViewModel();
        if (sid is null) return model;

        model.ClassroomOptions = await db.Classrooms
            .Where(c => c.SchoolId == sid && c.IsActive)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new SelectListItem(c.Name, c.Id.ToString()))
            .ToListAsync();
        model.SubjectOptions = await db.Subjects
            .Where(s => s.SchoolId == sid && s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new SelectListItem(s.Name, s.Id.ToString()))
            .ToListAsync();
        model.TeacherOptions = await db.StaffMembers
            .Where(s => s.SchoolId == sid)
            .OrderBy(s => s.FirstName).ThenBy(s => s.LastName)
            .Select(s => new SelectListItem(s.FirstName + " " + s.LastName, s.Id.ToString()))
            .ToListAsync();

        if (slot is not null)
        {
            model.Id = slot.Id;
            model.ClassroomId = slot.ClassroomId;
            model.SubjectId = slot.SubjectId;
            model.TeacherStaffId = slot.TeacherStaffId;
            model.DayOfWeek = slot.DayOfWeek;
            model.PeriodIndex = slot.PeriodIndex;
            model.Room = slot.Room;
        }
        return model;
    }
}

/// <summary>OR-07.2 TASK 07: ردیف هشدار زنگ برنامهٔ هفتگی که در الگوی روزانه‌اش ساعت تعریف‌شده ندارد.</summary>
public sealed class MissingBellRow
{
    public string DayFa { get; set; } = string.Empty;
    public int PeriodIndex { get; set; }
    public int Count { get; set; }
}