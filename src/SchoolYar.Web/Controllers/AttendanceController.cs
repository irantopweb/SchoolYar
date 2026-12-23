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
public class AttendanceController(
    SchoolYarDbContext db,
    IAuditService auditService,
    IMessageService messageService,
    SchoolYar.Web.Services.IBellScheduleService bellSchedule) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    // ---------- صفحه ثبت حضور ----------
    /// <summary>TASK 04: شناسهٔ کلاس‌های با تخصیص واقعی معلم (از برنامهٔ هفتگی)؛ null یعنی بدون محدودیت (مدیر/کادر).</summary>
    private async Task<List<Guid>?> TeacherScopedClassroomIdsAsync()
    {
        var role = User.FindFirst("active_role")?.Value;
        if (role != AppRoles.Teacher) return null; // مدیر/معاون/کادر: بدون محدودیت
        var uid = UserId;
        if (uid is null) return [];
        var staff = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == uid && !s.IsDeleted);
        if (staff is null) return [];
        return await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staff.Id && !s.IsDeleted)
            .Select(s => s.ClassroomId).Distinct().ToListAsync();
    }

    [HttpGet]
    [HasPermission(Permissions.AttendanceView)]
    public async Task<IActionResult> Mark(Guid? classroomId, string? date, int? period)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        DateTime day;
        if (!PersianDateHelper.TryResolveCalendarDay(date, out day))
        {
            day = PersianDateHelper.TodayInTimeZone();
            TempData["Error"] = "تاریخ واردشده معتبر نیست. لطفاً از قالب شمسی مانند ۱۴۰۵/۰۹/۲۵ استفاده کنید.";
        }

        var teacherScope = await TeacherScopedClassroomIdsAsync();
        var classroomQuery = db.Classrooms.Where(c => c.SchoolId == sid && c.IsActive);
        if (teacherScope is not null) classroomQuery = classroomQuery.Where(c => teacherScope.Contains(c.Id));
        var classrooms = await classroomQuery
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync();

        var options = classrooms
            .Select(c => new SelectListItem(c.Name, c.Id.ToString(), c.Id == classroomId))
            .ToList();

        Guid? targetClass = classroomId;
        if (targetClass is null || !classrooms.Any(c => c.Id == targetClass))
            targetClass = classrooms.FirstOrDefault()?.Id;

        var model = new AttendanceMarkViewModel
        {
            ClassroomId = targetClass,
            DateJalali = PersianDateHelper.ToJalaliString(day),
            ClassroomOptions = options,
        };

        // OR-06.1 TASK 04: انتخاب «حضور روزانه» یا «حضور یک جلسه/زنگ» از الگوی مؤثر همان روز
        var engineDay = ((int)day.DayOfWeek + 1) % 7; // شنبه=۰ … جمعه=۶
        var dayPattern = await bellSchedule.GetDayPatternAsync(sid, null, engineDay, day);
        model.PeriodOptions.Add(new SelectListItem("حضور روزانه (کل روز)", "", period is null));
        foreach (var pr in dayPattern.Rows.Where(r => r.Kind == BellPeriodKind.Lesson && r.PeriodIndex.HasValue)
                     .OrderBy(r => r.PeriodIndex))
        {
            model.PeriodOptions.Add(new SelectListItem(
                $"زنگ {pr.PeriodIndex} — {pr.Title} ({pr.StartTime.Hours:00}:{pr.StartTime.Minutes:00}–{pr.EndTime.Hours:00}:{pr.EndTime.Minutes:00})",
                pr.PeriodIndex!.Value.ToString(), period == pr.PeriodIndex));
        }
        model.PeriodIndex = period;

        if (targetClass is Guid cid)
        {
            var students = await db.Students
                .Where(s => s.SchoolId == sid && s.Status == StudentStatus.Active && s.ClassroomId == cid)
                .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
                .Select(s => new { s.Id, s.FirstName, s.LastName, s.FileNumber })
                .ToListAsync();

            if (period is int pIdx)
            {
                // حالت «جلسه/زنگ»: روز تعطیل → ثبت لازم نیست؛ نبود ساعت‌بندی → زمان‌بندی‌نشده
                if (dayPattern.IsHoliday)
                {
                    model.LessonBlocked = true;
                    model.LessonNoteFa = "این روز تعطیل رسمی است؛ ثبت حضور این جلسه لازم نیست.";
                }
                else
                {
                    var st = BellScheduleTimingRules.LessonState(dayPattern.Rows, pIdx,
                        PersianDateHelper.UtcToLocal(DateTime.UtcNow).TimeOfDay, isHoliday: dayPattern.IsHoliday);
                    model.LessonNoteFa = $"وضعیت جلسه: {LessonTimeStateFa.ToFa(st)}" +
                        (st == LessonTimeState.NotScheduled ? " — این زنگ در ساعت‌بندی مدرسه تعریف نشده است (به معنی لغو نیست)." : "");
                }

                var existingLesson = await db.LessonAttendanceRecords
                    .Where(a => a.SchoolId == sid && a.ClassroomId == cid && a.Date == day && a.PeriodIndex == pIdx)
                    .ToDictionaryAsync(a => a.StudentId, a => a);

                foreach (var st in students)
                {
                    existingLesson.TryGetValue(st.Id, out var rec);
                    model.Rows.Add(new AttendanceRowViewModel
                    {
                        StudentId = st.Id,
                        StudentName = st.FirstName + " " + st.LastName,
                        FileNumber = st.FileNumber,
                        Status = rec?.Status,
                        Note = rec?.Note,
                        HasRecord = rec is not null,
                    });
                }
            }
            else
            {
                var existing = await db.AttendanceRecords
                    .Where(a => a.SchoolId == sid && a.ClassroomId == cid && a.Date == day)
                    .ToDictionaryAsync(a => a.StudentId, a => a);

                foreach (var st in students)
                {
                    existing.TryGetValue(st.Id, out var rec);
                    model.Rows.Add(new AttendanceRowViewModel
                    {
                        StudentId = st.Id,
                        StudentName = st.FirstName + " " + st.LastName,
                        FileNumber = st.FileNumber,
                        // «ثبت نشده» = null (نه حاضرِ پیش‌فرض) — تمایز صفر از ثبت‌نکردن مهم است.
                        Status = rec?.Status,
                        Note = rec?.Note,
                        HasRecord = rec is not null,
                    });
                }
            }

            model.AlreadyMarked = model.Rows.Any(r => r.HasRecord);
            model.PresentCount = model.Rows.Count(r => r.Status == AttendanceStatus.Present);
            model.LateCount = model.Rows.Count(r => r.Status == AttendanceStatus.Late);
            model.AbsentCount = model.Rows.Count(r => r.Status == AttendanceStatus.Absent);
            model.ExcusedCount = model.Rows.Count(r => r.Status == AttendanceStatus.Excused);
            model.UnrecordedCount = model.Rows.Count(r => r.Status is null);
        }

        return View(model);
    }

    // ---------- ثبت دسته‌جمعی (Upsert) + اعلان غیبت ----------
    [HttpPost]
    [HasPermission(Permissions.AttendanceManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(MarkAttendanceForm form)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var classroom = await db.Classrooms.FirstOrDefaultAsync(c => c.SchoolId == sid && c.Id == form.ClassroomId);
        if (classroom is null)
        {
            TempData["Error"] = "کلاس انتخاب‌شده یافت نشد.";
            return RedirectToAction(nameof(Mark));
        }

        // TASK 04: کنترل سمت سرور — معلم فقط بتواند حضور کلاس‌های با تخصیص واقعی خود را ثبت کند (نه صرفاً مخفی‌سازی فیلتر)
        var teacherScopeSave = await TeacherScopedClassroomIdsAsync();
        if (teacherScopeSave is not null && !teacherScopeSave.Contains(form.ClassroomId))
        {
            TempData["Error"] = "این کلاس در محدوده تدریس شما نیست.";
            return RedirectToAction(nameof(Mark));
        }

        if (!PersianDateHelper.TryResolveCalendarDay(form.Date, out var day))
        {
            TempData["Error"] = "تاریخ واردشده معتبر نیست؛ حضور و غیاب ثبت نشد. لطفاً از قالب شمسی مانند ۱۴۰۵/۰۹/۲۵ استفاده کنید.";
            return RedirectToAction(nameof(Mark), new { classroomId = form.ClassroomId });
        }

        // فقط دانش‌آموزان فعال همان کلاس قابل ثبت‌اند (جلوگیری از تزریق)
        var students = await db.Students
            .Where(s => s.SchoolId == sid && s.ClassroomId == form.ClassroomId && s.Status == StudentStatus.Active)
            .Select(s => new { s.Id, Name = s.FirstName + " " + s.LastName })
            .ToListAsync();
        var nameById = students.ToDictionary(s => s.Id, s => s.Name);
        var validIds = nameById.Keys.ToHashSet();

        // OR-06.1 TASK 04: ثبت «حضور هر جلسه/زنگ» در جدول مستقل — آمار حضور روزانه دست‌نخورده می‌ماند
        if (form.PeriodIndex is int periodNo)
        {
            var pat = await bellSchedule.GetDayPatternAsync(sid, null, ((int)day.DayOfWeek + 1) % 7, day);
            if (pat.IsHoliday)
            {
                TempData["Error"] = "این روز تعطیل رسمی است؛ ثبت حضور این جلسه لازم نیست.";
                return RedirectToAction(nameof(Mark), new { classroomId = form.ClassroomId, date = PersianDateHelper.ToJalaliString(day), period = form.PeriodIndex });
            }

            var existLesson = await db.LessonAttendanceRecords
                .Where(a => a.SchoolId == sid && a.ClassroomId == form.ClassroomId && a.Date == day && a.PeriodIndex == periodNo)
                .ToListAsync();
            var bySt = existLesson.ToDictionary(a => a.StudentId);
            int cNew = 0, cUpd = 0;
            var nowL = DateTime.UtcNow;
            foreach (var entry in form.Entries)
            {
                if (!validIds.Contains(entry.StudentId)) continue;
                if (entry.Status is null) continue;
                if (bySt.TryGetValue(entry.StudentId, out var recL))
                {
                    recL.Status = entry.Status.Value;
                    recL.Note = string.IsNullOrWhiteSpace(entry.Note) ? null : entry.Note.Trim();
                    recL.RecordedByUserId = UserId;
                    recL.RecordedAt = nowL;
                    cUpd++;
                }
                else
                {
                    db.LessonAttendanceRecords.Add(new LessonAttendanceRecord
                    {
                        SchoolId = sid.Value,
                        StudentId = entry.StudentId,
                        ClassroomId = form.ClassroomId,
                        Date = day,
                        PeriodIndex = periodNo,
                        Status = entry.Status.Value,
                        Note = string.IsNullOrWhiteSpace(entry.Note) ? null : entry.Note.Trim(),
                        RecordedByUserId = UserId,
                        RecordedAt = nowL,
                    });
                    cNew++;
                }
            }
            await db.SaveChangesAsync();
            await auditService.LogAsync(nameof(LessonAttendanceRecord), form.ClassroomId.ToString(), AuditAction.Update,
                summaryFa: $"حضور جلسهٔ زنگ {periodNo} کلاس «{classroom.Name}» در {PersianDateHelper.ToJalaliString(day)} ثبت شد ({cNew} جدید، {cUpd} به‌روزرسانی).",
                schoolId: sid);
            TempData["Success"] = $"حضور جلسهٔ زنگ {periodNo} ثبت شد ({cNew} جدید، {cUpd} به‌روزرسانی). آمار حضور روزانه دست‌نخورده ماند.";
            return RedirectToAction(nameof(Mark), new { classroomId = form.ClassroomId, date = PersianDateHelper.ToJalaliString(day), period = periodNo });
        }

        var existing = await db.AttendanceRecords
            .Where(a => a.SchoolId == sid && a.ClassroomId == form.ClassroomId && a.Date == day)
            .ToListAsync();
        var byStudent = existing.ToDictionary(a => a.StudentId);

        var now = DateTime.UtcNow;
        var created = 0;
        var updated = 0;
        var absentNames = new List<string>();

        foreach (var entry in form.Entries)
        {
            if (!validIds.Contains(entry.StudentId)) continue;
            // «ثبت نشده» (null) رکورد نمی‌سازد و رکورد موجود را دست نمی‌زند — صفرِ مصنوعی ساخته نمی‌شود.
            if (entry.Status is null) continue;

            if (byStudent.TryGetValue(entry.StudentId, out var rec))
            {
                rec.Status = entry.Status.Value;
                rec.Note = string.IsNullOrWhiteSpace(entry.Note) ? null : entry.Note.Trim();
                rec.RecordedByUserId = UserId;
                rec.RecordedAt = now;
                updated++;
            }
            else
            {
                db.AttendanceRecords.Add(new AttendanceRecord
                {
                    SchoolId = sid.Value,
                    StudentId = entry.StudentId,
                    ClassroomId = form.ClassroomId,
                    Date = day,
                    Status = entry.Status.Value,
                    Note = string.IsNullOrWhiteSpace(entry.Note) ? null : entry.Note.Trim(),
                    RecordedByUserId = UserId,
                    RecordedAt = now,
                });
                created++;
            }

            if (AttendanceRules.IsUnexcusedAbsent(entry.Status.Value))
                absentNames.Add(nameById[entry.StudentId]);
        }

        await db.SaveChangesAsync();

        await auditService.LogAsync(nameof(AttendanceRecord), form.ClassroomId.ToString(), AuditAction.Update,
            summaryFa: $"حضور و غیاب کلاس «{classroom.Name}» در {PersianDateHelper.ToJalaliString(day)} ثبت شد ({created} جدید، {updated} به‌روزرسانی).",
            schoolId: sid);

        // اعلان غیبت بدون توجیه به مسئولان (یک خلاصه در روز، با DedupeKey)
        if (absentNames.Count > 0)
        {
            var admins = await db.UserSchoolRoles
                .Where(r => r.SchoolId == sid && r.IsActive &&
                    (r.Role == AppRoles.SchoolAdmin || r.Role == AppRoles.DeputyEducation || r.Role == AppRoles.DeputyDisciplinary))
                .Select(r => r.UserId).Distinct().ToListAsync();

            var preview = string.Join("، ", absentNames.Take(8));
            if (absentNames.Count > 8) preview += " و …";
            foreach (var adminId in admins)
            {
                await messageService.SendAsync(sid.Value, adminId,
                    "غیبت بدون توجیه ثبت شد",
                    $"در تاریخ {PersianDateHelper.ToJalaliString(day)}، غیبت بدون توجیه {absentNames.Count} دانش‌آموز در کلاس «{classroom.Name}» ثبت شد: {preview}",
                    MessageType.Task, $"/Attendance/Report?classroomId={form.ClassroomId}",
                    $"attendance-absent-{sid}-{day:yyyyMMdd}-{form.ClassroomId}");
            }
        }

        // اعلان غیبت بدون توجیه به والدین (از طریق لینک کاربری والد در StudentGuardian)
        // توجه: IsUnexcusedAbsent (== Absent) اینجا inline شد چون EF نمی‌تواند متد استاتیک
        // را به SQL ترجمه کند (باگ ۵۰۰ که E2E فاز ۳ كشف کرد).
        var absentStudentIds = await db.AttendanceRecords
            .Where(a => a.SchoolId == sid && a.ClassroomId == form.ClassroomId && a.Date == day
                && a.Status == AttendanceStatus.Absent)
            .Select(a => a.StudentId).ToListAsync();
        if (absentStudentIds.Count > 0)
        {
            var guardianLinks = await db.StudentGuardians
                .Where(l => absentStudentIds.Contains(l.StudentId) && l.Guardian.UserId != null)
                .Select(l => new { l.StudentId, GuardianUserId = l.Guardian.UserId!.Value }).ToListAsync();
            foreach (var g in guardianLinks.GroupBy(x => x.GuardianUserId))
            {
                await messageService.SendAsync(sid.Value, g.Key,
                    "اعلان غیبت دانش‌آموز",
                    $"در تاریخ {PersianDateHelper.ToJalaliString(day)} غیبت بدون توجیه برای فرزند/فرزندان شما ثبت شد.",
                    MessageType.Task, "/ParentPortal",
                    $"attendance-parent-{sid}-{day:yyyyMMdd}-{g.Key}");
            }
        }

        TempData["Success"] = "حضور و غیاب با موفقیت ثبت شد.";
        return RedirectToAction(nameof(Mark), new { classroomId = form.ClassroomId, date = form.Date });
    }

    // ---------- گزارش دوره‌ای ----------
    [HttpGet]
    [HasPermission(Permissions.AttendanceView)]
    public async Task<IActionResult> Report(Guid? classroomId, string? from, string? to)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var today = PersianDateHelper.TodayInTimeZone();
        DateTime toDay, fromDay;
        var rangeValid = true;
        if (!PersianDateHelper.TryResolveCalendarDay(to, out toDay)) { toDay = today; rangeValid = false; }
        if (string.IsNullOrWhiteSpace(from)) fromDay = today.AddDays(-30);
        else if (!PersianDateHelper.TryResolveCalendarDay(from, out fromDay)) { fromDay = today.AddDays(-30); rangeValid = false; }
        if (!rangeValid) TempData["Error"] = "بازهٔ تاریخ واردشده معتبر نیست؛ بازهٔ پیش‌فرض (۳۰ روز اخیر) اعمال شد.";
        if (fromDay > toDay) (fromDay, toDay) = (toDay, fromDay);

        var classrooms = await db.Classrooms
            .Where(c => c.SchoolId == sid && c.IsActive)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name }).ToListAsync();
        var options = classrooms.Select(c => new SelectListItem(c.Name, c.Id.ToString(), c.Id == classroomId)).ToList();

        var model = new AttendanceReportViewModel
        {
            ClassroomId = classroomId,
            FromJalali = PersianDateHelper.ToJalaliString(fromDay),
            ToJalali = PersianDateHelper.ToJalaliString(toDay),
            ClassroomOptions = options,
        };

        var studentQuery = db.Students.Where(s => s.SchoolId == sid && s.Status == StudentStatus.Active);
        if (classroomId is not null) studentQuery = studentQuery.Where(s => s.ClassroomId == classroomId);
        var students = await studentQuery
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new { s.Id, s.FirstName, s.LastName, s.FileNumber })
            .ToListAsync();

        var recordQuery = db.AttendanceRecords
            .Where(a => a.SchoolId == sid && a.Date >= fromDay && a.Date <= toDay);
        if (classroomId is not null) recordQuery = recordQuery.Where(a => a.ClassroomId == classroomId);
        var records = await recordQuery.ToListAsync();
        var byStudent = records.GroupBy(a => a.StudentId).ToDictionary(g => g.Key, g => g.ToList());

        var allStatuses = new List<AttendanceStatus>();
        foreach (var st in students)
        {
            byStudent.TryGetValue(st.Id, out var list);
            var statuses = list?.Select(a => a.Status).ToList() ?? [];
            allStatuses.AddRange(statuses);
            model.Rows.Add(new AttendanceReportRow
            {
                StudentId = st.Id,
                StudentName = st.FirstName + " " + st.LastName,
                FileNumber = st.FileNumber,
                PresentCount = statuses.Count(s => s == AttendanceStatus.Present),
                LateCount = statuses.Count(s => s == AttendanceStatus.Late),
                AbsentCount = statuses.Count(s => s == AttendanceStatus.Absent),
                ExcusedCount = statuses.Count(s => s == AttendanceStatus.Excused),
                RecordedDays = statuses.Count,
                Rate = AttendanceRules.ComputeAttendanceRate(statuses),
            });
        }
        model.TotalStudents = students.Count;
        model.OverallRate = AttendanceRules.ComputeAttendanceRate(allStatuses);

        // OR-06 TASK 05: پوشش ثبت حضور هر کلاس در «روز پایان بازه» — کلاس‌های ثبت‌نشده برای مدیر
        var activeByClass = await db.Students
            .Where(s => s.SchoolId == sid && s.Status == StudentStatus.Active)
            .GroupBy(s => s.ClassroomId)
            .Select(g => new { ClassroomId = g.Key, Count = g.Count() })
            .ToListAsync();
        var recordedByClass = await db.AttendanceRecords
            .Where(a => a.SchoolId == sid && a.Date == toDay)
            .Select(a => new { a.ClassroomId, a.StudentId }).Distinct().ToListAsync();
        model.ClassCoverage = classrooms.Select(c =>
        {
            var act = activeByClass.FirstOrDefault(x => x.ClassroomId == c.Id)?.Count ?? 0;
            var recd = recordedByClass.Count(x => x.ClassroomId == c.Id);
            return new ClassCoverageRow
            {
                ClassroomId = c.Id,
                ClassroomName = c.Name,
                ActiveStudents = act,
                RecordedStudents = recd,
                UnrecordedStudents = Math.Max(0, act - recd),
                CoveragePercent = act > 0 ? Math.Round(recd * 100.0 / act, 1) : 0,
            };
        }).ToList();
        return View(model);
    }

    // ---------- OR-06 TASK 05: اصلاح رکورد حضور با دلیل اجباری (Auditپذیر) ----------
    [HttpPost]
    [HasPermission(Permissions.AttendanceManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Correct(Guid classroomId, string dateJalali, Guid studentId, AttendanceStatus status, string? note, string? reason)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "ثبت دلیل اصلاح الزامی است.";
            return RedirectToAction(nameof(Mark), new { classroomId, date = dateJalali });
        }
        if (!PersianDateHelper.TryResolveCalendarDay(dateJalali, out var day))
        {
            TempData["Error"] = "تاریخ واردشده معتبر نیست.";
            return RedirectToAction(nameof(Mark), new { classroomId });
        }
        var rec = await db.AttendanceRecords.IgnoreQueryFilters()
            .FirstOrDefaultAsync(a => a.SchoolId == sid && a.ClassroomId == classroomId && a.StudentId == studentId && a.Date == day && !a.IsDeleted);
        if (rec is null)
        {
            TempData["Error"] = "رکوردی برای این دانش‌آموز در این روز ثبت نشده است.";
            return RedirectToAction(nameof(Mark), new { classroomId, date = dateJalali });
        }
        var scope = await TeacherScopedClassroomIdsAsync();
        if (scope is not null && !scope.Contains(rec.ClassroomId))
        {
            TempData["Error"] = "این کلاس در محدودهٔ تدریس شما نیست.";
            return RedirectToAction(nameof(Mark), new { classroomId = rec.ClassroomId, date = dateJalali });
        }
        var from = rec.Status;
        rec.Status = status;
        rec.Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        rec.CorrectedByUserId = UserId;
        rec.CorrectedAtUtc = DateTime.UtcNow;
        rec.CorrectionReasonFa = reason.Trim();
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AttendanceRecord), rec.Id.ToString(), AuditAction.Update,
            summaryFa: $"اصلاح رکورد حضور ({AttendanceRules.ToFa(from)} ← {AttendanceRules.ToFa(status)}) — دلیل: {reason.Trim()}", schoolId: sid);
        TempData["Success"] = "رکورد حضور اصلاح و در تاریخچه ثبت شد.";
        return RedirectToAction(nameof(Mark), new { classroomId = rec.ClassroomId, date = dateJalali });
    }
}