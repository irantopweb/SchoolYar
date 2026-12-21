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
public class GradingController(
    SchoolYarDbContext db,
    IAuditService auditService,
    SchoolYar.Web.Services.IEducationAccessService access,
    ICalendarSyncService calendarSync,
    INotificationDispatcher notifications) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private string ActiveRole => User.FindFirst("active_role")?.Value ?? "";

    // ---------- فهرست آزمون‌ها ----------
    [HttpGet]
    [HasPermission(Permissions.GradingView)]
    public async Task<IActionResult> Index(Guid? classroomId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        // TASK 02/04: For teachers, only classes under their instruction (shared access policy)
        var (isTeacher, staffId) = await access.GetTeacherScopeAsync(ActiveRole, UserId);
        var classroomQuery = db.Classrooms.Where(c => c.SchoolId == sid && c.IsActive);
        if (isTeacher && staffId is not null)
        {
            var taughtIds = await access.TaughtClassroomIdsAsync(staffId.Value);
            classroomQuery = classroomQuery.Where(c => taughtIds.Contains(c.Id));
        }
        var classrooms = await classroomQuery
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name }).ToListAsync();
        var options = classrooms.Select(c => new SelectListItem(c.Name, c.Id.ToString(), c.Id == classroomId)).ToList();

        var query = db.Exams.AsNoTracking().Where(e => e.SchoolId == sid);
        if (classroomId is not null) query = query.Where(e => e.ClassroomId == classroomId);

        var examList = await query
            .OrderByDescending(e => e.Date)
            .Select(e => new
            {
                e.Id, e.Title, e.Subject, e.SubjectId, e.Type, e.Date, e.MaxScore, e.ClassroomId,
                ClassName = e.Classroom.Name,
            })
            .ToListAsync();

        // TASK 02: Teacher scope — only exams for classes/subjects the teacher actually teaches
        if (isTeacher && staffId is not null)
        {
            var taughtMap = await access.TaughtSubjectsByClassroomAsync(staffId.Value);
            var allTaughtIds = taughtMap.Values.SelectMany(v => v).Distinct().ToList();
            var subjNames = await db.Subjects.AsNoTracking().Where(s => allTaughtIds.Contains(s.Id))
                .Select(s => new { s.Id, s.Name }).ToDictionaryAsync(x => x.Id, x => x.Name);
            examList = examList.Where(e =>
                (e.SubjectId is Guid esid && taughtMap.TryGetValue(e.ClassroomId, out var byClass1) && byClass1.Contains(esid))
                || (e.SubjectId is null && taughtMap.TryGetValue(e.ClassroomId, out var byClass2)
                    && byClass2.Any(tSid => subjNames.TryGetValue(tSid, out var nm) && nm == e.Subject))
            ).ToList();
        }

        var examIds = examList.Select(e => e.Id).ToList();
        var scoreRows = await db.Scores
            .Where(s => examIds.Contains(s.ExamId))
            .Select(s => new { s.ExamId, s.ScoreValue, Max = s.Exam.MaxScore })
            .ToListAsync();
        var stats = scoreRows.GroupBy(s => s.ExamId)
            .ToDictionary(g => g.Key, g => new
            {
                Count = g.Count(),
                AvgPct = Math.Round(g.Average(s => GradingRules.Percentage(s.ScoreValue, s.Max)), 1),
            });

        var classIds = examList.Select(e => e.ClassroomId).Distinct().ToList();
        var studentCounts = await db.Students
            .Where(s => s.SchoolId == sid && s.Status == StudentStatus.Active && s.ClassroomId != null && classIds.Contains(s.ClassroomId.Value))
            .GroupBy(s => s.ClassroomId!.Value)
            .Select(g => new { ClassId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ClassId, x => x.Count);

        var model = new GradingIndexViewModel
        {
            ClassroomId = classroomId,
            ClassroomOptions = options,
            TotalCount = examList.Count,
            Exams = examList.Select(e => new ExamListRow
            {
                Id = e.Id,
                Title = e.Title,
                Subject = e.Subject,
                ClassName = e.ClassName,
                TypeFa = Exam.ToFa(e.Type),
                DateJalali = PersianDateHelper.ToJalaliString(e.Date),
                MaxScore = e.MaxScore,
                ScoredCount = stats.TryGetValue(e.Id, out var st) ? st.Count : 0,
                StudentCount = studentCounts.TryGetValue(e.ClassroomId, out var cnt) ? cnt : 0,
                AveragePercent = stats.TryGetValue(e.Id, out var st2) ? st2.AvgPct : 0,
            }).ToList(),
        };
        return View(model);
    }

    // ---------- فرم ایجاد آزمون ----------
    [HttpGet]
    [HasPermission(Permissions.GradingManage)]
    public async Task<IActionResult> Create() => View("Form", await BuildExamFormAsync());

    [HttpPost]
    [HasPermission(Permissions.GradingManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ExamFormViewModel model)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var classroom = await db.Classrooms.FirstOrDefaultAsync(c => c.SchoolId == sid && c.Id == model.ClassroomId);
        if (classroom is null)
        {
            ModelState.AddModelError(nameof(model.ClassroomId), "کلاس یافت نشد.");
            return await FormWithErrorAsync(model);
        }

        if (!TryParseDay(model.DateJalali, out var day))
        {
            ModelState.AddModelError(nameof(model.DateJalali), "تاریخ شمسی معتبر نیست. مثال: 1404/09/20");
            return await FormWithErrorAsync(model);
        }

        // TASK 04: درس از موجودیت واقعی Subject (نه متن آزاد) + کنترل سمت سرور تخصیص معتبر تدریس
        Subject? subject = null;
        if (model.SubjectId is Guid subjectId)
            subject = await db.Subjects.FirstOrDefaultAsync(s => s.SchoolId == sid && s.Id == subjectId && s.IsActive && !s.IsDeleted);
        if (subject is null)
        {
            ModelState.AddModelError(nameof(model.SubjectId), "درس معتبر انتخاب نشده است؛ درس را از فهرست دروس انتخاب کنید.");
            return await FormWithErrorAsync(model);
        }
        var (isTeacher, staffId) = await access.GetTeacherScopeAsync(ActiveRole, UserId);
        if (isTeacher && staffId is not null)
        {
            if (!await access.CanAccessClassroomAsync(ActiveRole, UserId, classroom.Id))
            {
                ModelState.AddModelError(nameof(model.ClassroomId), "کلاس انتخاب‌شده در محدودهٔ تدریس شما نیست.");
                return await FormWithErrorAsync(model);
            }
            var taught = await access.TaughtSubjectsByClassroomAsync(staffId.Value);
            if (!taught.TryGetValue(classroom.Id, out var taughtSubjects) || !taughtSubjects.Contains(subject.Id))
            {
                ModelState.AddModelError(nameof(model.SubjectId), "این درس در کلاس انتخاب‌شده توسط شما تدریس نمی‌شود.");
                return await FormWithErrorAsync(model);
            }
        }

        // TASK 04: تاریخ و ساعت دقیق برگزاری
        var dateTime = day.Date;
        if (!string.IsNullOrWhiteSpace(model.TimeString) && TimeSpan.TryParse(model.TimeString.Trim(), out var timeOfDay))
            dateTime = dateTime + timeOfDay;

        var exam = new Exam
        {
            SchoolId = sid.Value,
            ClassroomId = classroom.Id,
            AcademicYearId = model.AcademicYearId ?? classroom.AcademicYearId,
            Title = model.Title.Trim(),
            SubjectId = subject.Id,
            Subject = subject.Name,
            Type = model.Type,
            Date = dateTime,
            MaxScore = model.MaxScore,
            Status = ExamStatus.Draft,
        };
        db.Exams.Add(exam);
        await db.SaveChangesAsync();

        // TASK 04: پیوند رویداد آزمون به تقویم مدرسه (Upsert — ایجاد تکراری نمی‌شود)
        await calendarSync.SyncExamAsync(sid.Value, exam.Id, exam.Title,
            PersianDateHelper.JalaliToUtc(exam.Date), true, "Student,Parent");

        await auditService.LogAsync(nameof(Exam), exam.Id.ToString(), AuditAction.Create,
            summaryFa: $"آزمون «{exam.Title}» ({exam.Subject}) برای کلاس {classroom.Name} ایجاد شد.",
            schoolId: sid);

        TempData["Success"] = "آزمون ایجاد شد. اکنون نمرات را ثبت کنید.";
        return RedirectToAction(nameof(EnterScores), new { id = exam.Id });
    }

    private async Task<IActionResult> FormWithErrorAsync(ExamFormViewModel model)
    {
        var fresh = await BuildExamFormAsync();
        fresh.ClassroomId = model.ClassroomId;
        fresh.AcademicYearId = model.AcademicYearId;
        fresh.Title = model.Title;
        fresh.Subject = model.Subject;
        fresh.SubjectId = model.SubjectId;
        fresh.TimeString = model.TimeString;
        fresh.Type = model.Type;
        fresh.DateJalali = model.DateJalali;
        fresh.MaxScore = model.MaxScore;
        return View("Form", fresh);
    }

    private async Task<ExamFormViewModel> BuildExamFormAsync()
    {
        var sid = SchoolId;
        var model = new ExamFormViewModel
        {
            DateJalali = PersianDateHelper.ToJalaliString(PersianDateHelper.TodayInTimeZone()),
            TypeOptions = Enum.GetValues<ExamType>().Select(t => new SelectListItem(Exam.ToFa(t), t.ToString())).ToList(),
        };
        if (sid is null) return model;

        // TASK 04: For teachers, only classes under their instruction; subjects from the real Subject entity (class↔subject dependency)
        var (isTeacher, staffId) = await access.GetTeacherScopeAsync(ActiveRole, UserId);
        model.TeacherScoped = isTeacher;
        var classroomQuery = db.Classrooms.Where(c => c.SchoolId == sid && c.IsActive);
        var subjectQuery = db.Subjects.Where(s => s.SchoolId == sid && s.IsActive && !s.IsDeleted);
        Dictionary<Guid, List<Guid>>? taughtMap = null;
        if (isTeacher && staffId is not null)
        {
            var taughtIds = await access.TaughtClassroomIdsAsync(staffId.Value);
            classroomQuery = classroomQuery.Where(c => taughtIds.Contains(c.Id));
            taughtMap = await access.TaughtSubjectsByClassroomAsync(staffId.Value);
            var taughtSubjectIds = taughtMap.Values.SelectMany(v => v).Distinct().ToList();
            subjectQuery = subjectQuery.Where(s => taughtSubjectIds.Contains(s.Id));
        }
        model.ClassroomOptions = await classroomQuery
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new SelectListItem(c.Name, c.Id.ToString()))
            .ToListAsync();
        var subjectRows = await subjectQuery.OrderBy(s => s.Name)
            .Select(s => new { s.Id, s.Name }).ToListAsync();
        model.SubjectOptions = subjectRows.Select(s => new ExamSubjectOption
        {
            Id = s.Id,
            Name = s.Name,
            ClassroomIds = taughtMap is null
                ? []
                : taughtMap.Where(kv => kv.Value.Contains(s.Id)).Select(kv => kv.Key).ToList(),
        }).ToList();

        var years = await db.AcademicYears.Where(y => y.SchoolId == sid)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new { y.Id, y.Title, y.IsCurrent }).ToListAsync();
        model.YearOptions = years.Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.IsCurrent)).ToList();
        return model;
    }

    private static bool TryParseDay(string? input, out DateTime day)
    {
        // فقط شمسی یا ISO میلادی سخت‌گیرانه؛ سال‌های غیرممکن (مثل ۷۸۴) و قالب‌های مبهم رد می‌شوند
        if (PersianDateHelper.TryParseJalali(input, out var jalali)) { day = jalali.Date; return true; }
        if (PersianDateHelper.TryParseGregorianIsoDay(input, out var iso)) { day = iso; return true; }
        day = PersianDateHelper.TodayInTimeZone();
        return false;
    }

    // ---------- ثبت نمرات ----------
    [HttpGet]
    [HasPermission(Permissions.GradingView)]
    public async Task<IActionResult> EnterScores(Guid id)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var exam = await db.Exams.Include(e => e.Classroom)
            .FirstOrDefaultAsync(e => e.SchoolId == sid && e.Id == id);
        if (exam is null) return NotFound();
        // TASK 02/05: معلم فقط میز نمرات آزمون‌های کلاس/درس خود را ببیند
        if (!await access.CanManageExamAsync(ActiveRole, UserId, exam)) return Forbid();

        var students = await db.Students
            .Where(s => s.SchoolId == sid && s.Status == StudentStatus.Active && s.ClassroomId == exam.ClassroomId)
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new { s.Id, s.FirstName, s.LastName, s.FileNumber })
            .ToListAsync();
        var existing = await db.Scores
            .Where(s => s.SchoolId == sid && s.ExamId == exam.Id)
            .ToDictionaryAsync(s => s.StudentId, s => s);

        var model = new ScoreEntryViewModel { Exam = exam, ClassName = exam.Classroom.Name };
        foreach (var st in students)
        {
            existing.TryGetValue(st.Id, out var sc);
            model.Rows.Add(new ScoreEntryRow
            {
                StudentId = st.Id,
                StudentName = st.FirstName + " " + st.LastName,
                FileNumber = st.FileNumber,
                ScoreValue = sc?.ScoreValue,
                Comment = sc?.Comment,
            });
        }
        // TASK 05: غیبت موجه از میانگین کنار گذاشته می‌شود (جریمه نمی‌شود)؛ غیبت غیرموجه = صفر محاسبه می‌شود
        var scored = model.Rows.Where(r => r.ScoreValue.HasValue && r.Comment != "غیبت موجه").Select(r => r.ScoreValue!.Value).ToList();
        model.ScoredCount = scored.Count;
        model.AveragePercent = scored.Count > 0
            ? Math.Round(scored.Average(v => GradingRules.Percentage(v, exam.MaxScore)), 1)
            : 0;
        return View(model);
    }

    [HttpPost]
    [HasPermission(Permissions.GradingManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveScores(SaveScoresForm form)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var exam = await db.Exams.FirstOrDefaultAsync(e => e.SchoolId == sid && e.Id == form.ExamId);
        if (exam is null) return NotFound();
        // TASK 02/05: جلوگیری از ثبت/تغییر نمرهٔ آزمون سایر معلمان
        if (!await access.CanManageExamAsync(ActiveRole, UserId, exam)) return Forbid();

        var validIds = await db.Students
            .Where(s => s.SchoolId == sid && s.Status == StudentStatus.Active && s.ClassroomId == exam.ClassroomId)
            .Select(s => s.Id).ToListAsync();
        var validSet = validIds.ToHashSet();

        var existing = await db.Scores
            .Where(s => s.SchoolId == sid && s.ExamId == exam.Id)
            .ToListAsync();
        var byStudent = existing.ToDictionary(s => s.StudentId);

        var created = 0;
        var updated = 0;
        var invalid = 0;
        foreach (var entry in form.Entries)
        {
            if (!validSet.Contains(entry.StudentId)) { invalid++; continue; }
            if (entry.ScoreValue is null) { if (byStudent.TryGetValue(entry.StudentId, out var exRow)) db.Scores.Remove(exRow); continue; } // خانه خالی = بدون نمره
            if (entry.ScoreValue < 0 || entry.ScoreValue > exam.MaxScore) { invalid++; continue; }

            if (byStudent.TryGetValue(entry.StudentId, out var sc))
            {
                sc.ScoreValue = entry.ScoreValue.Value;
                sc.Comment = string.IsNullOrWhiteSpace(entry.Comment) ? null : entry.Comment.Trim();
                sc.RecordedByUserId = UserId;
                updated++;
            }
            else
            {
                db.Scores.Add(new Score
                {
                    SchoolId = sid.Value,
                    ExamId = exam.Id,
                    StudentId = entry.StudentId,
                    ScoreValue = entry.ScoreValue.Value,
                    Comment = string.IsNullOrWhiteSpace(entry.Comment) ? null : entry.Comment.Trim(),
                    RecordedByUserId = UserId,
                });
                created++;
            }
        }
        // TASK 05: پیش‌نویس → آمادهٔ ثبت نمره (با ثبت اولین نمره؛ هنوز منتشر نشده)
        if ((created + updated) > 0 && exam.Status == ExamStatus.Draft)
            exam.Status = ExamStatus.ScoreReady;
        await db.SaveChangesAsync();

        await auditService.LogAsync(nameof(Score), exam.Id.ToString(), AuditAction.Update,
            summaryFa: $"نمرات آزمون «{exam.Title}» ثبت/به‌روزرسانی شد ({created} جدید، {updated} ویرایش).",
            schoolId: sid);

        TempData["Success"] = invalid > 0
            ? $"نمرات ثبت شد. {invalid} مورد نامعتبر (خارج از بازه یا دانش‌آموز نامربوط) نادیده گرفته شد."
            : "نمرات با موفقیت ثبت شد.";
        return RedirectToAction(nameof(EnterScores), new { id = exam.Id });
    }

    // ---------- انتشار نتایج آزمون ----------

    /// <summary>
    /// انتشار نتایج آزمون (TASK 05): نمرات برای دانش‌آموز و والد قابل مشاهده می‌شود + اعلان یکتا.
    /// پیش از انتشار، نمرات برای دانش‌آموز/والد «پیش‌نویس» محسوب و نمایش داده نمی‌شوند.
    /// </summary>
    [HttpPost]
    [HasPermission(Permissions.GradingManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PublishExam(Guid id)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var exam = await db.Exams.Include(e => e.Classroom)
            .FirstOrDefaultAsync(e => e.SchoolId == sid && e.Id == id && !e.IsDeleted);
        if (exam is null) return NotFound();
        if (!await access.CanManageExamAsync(ActiveRole, UserId, exam)) return Forbid();
        if (exam.Status == ExamStatus.Published)
        {
            TempData["Warning"] = "نتایج این آزمون قبلاً منتشر شده است.";
            return RedirectToAction(nameof(Index), new { classroomId = exam.ClassroomId });
        }
        var hasScores = await db.Scores.AnyAsync(s => s.ExamId == id && !s.IsDeleted);
        if (!hasScores)
        {
            TempData["Error"] = "هنوز نمره‌ای برای این آزمون ثبت نشده است؛ ابتدا نمرات را ثبت و سپس منتشر کنید.";
            return RedirectToAction(nameof(EnterScores), new { id });
        }
        exam.Status = ExamStatus.Published;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(Exam), id.ToString(), AuditAction.Update,
            summaryFa: $"نتایج آزمون «{exam.Title}» منتشر شد.", schoolId: sid);

        // اعلان برای دانش‌آموزان کلاس (dedupe — انتشار تکراری اعلان تکراری نمی‌سازد)
        var userIds = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && s.Status == StudentStatus.Active && s.ClassroomId == exam.ClassroomId
                && s.UserId != null && !s.IsDeleted)
            .Select(s => s.UserId!.Value).ToListAsync();
        if (userIds.Count > 0)
            await notifications.NotifyAsync(sid.Value, userIds, new NotificationMessage(MessageType.GradePublished,
                "نتایج آزمون منتشر شد",
                $"نتایج «{exam.Title}» ({exam.Subject}) منتشر شد. نمرهٔ خود را در پنل آموزشی مشاهده کنید.",
                $"/StudentPortal/Subject/{exam.ClassroomId}?tab=grades", $"exam-pub-{exam.Id}"));

        TempData["Success"] = "نتایج آزمون منتشر شد و برای دانش‌آموز و والد قابل مشاهده است.";
        return RedirectToAction(nameof(Index), new { classroomId = exam.ClassroomId });
    }
}