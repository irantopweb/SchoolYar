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
    IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    // ---------- فهرست آزمون‌ها ----------
    [HttpGet]
    [HasPermission(Permissions.GradingView)]
    public async Task<IActionResult> Index(Guid? classroomId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var classrooms = await db.Classrooms
            .Where(c => c.SchoolId == sid && c.IsActive)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name }).ToListAsync();
        var options = classrooms.Select(c => new SelectListItem(c.Name, c.Id.ToString(), c.Id == classroomId)).ToList();

        var query = db.Exams.AsNoTracking().Where(e => e.SchoolId == sid);
        if (classroomId is not null) query = query.Where(e => e.ClassroomId == classroomId);

        var examList = await query
            .OrderByDescending(e => e.Date)
            .Select(e => new
            {
                e.Id, e.Title, e.Subject, e.Type, e.Date, e.MaxScore, e.ClassroomId,
                ClassName = e.Classroom.Name,
            })
            .ToListAsync();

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

        var exam = new Exam
        {
            SchoolId = sid.Value,
            ClassroomId = classroom.Id,
            AcademicYearId = classroom.AcademicYearId,
            Title = model.Title.Trim(),
            Subject = model.Subject.Trim(),
            Type = model.Type,
            Date = day,
            MaxScore = model.MaxScore,
        };
        db.Exams.Add(exam);
        await db.SaveChangesAsync();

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

        model.ClassroomOptions = await db.Classrooms
            .Where(c => c.SchoolId == sid && c.IsActive)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new SelectListItem(c.Name, c.Id.ToString()))
            .ToListAsync();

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
        var scored = model.Rows.Where(r => r.ScoreValue.HasValue).Select(r => r.ScoreValue!.Value).ToList();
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
            if (entry.ScoreValue is null) continue; // خانه خالی = بدون نمره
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
        await db.SaveChangesAsync();

        await auditService.LogAsync(nameof(Score), exam.Id.ToString(), AuditAction.Update,
            summaryFa: $"نمرات آزمون «{exam.Title}» ثبت/به‌روزرسانی شد ({created} جدید، {updated} ویرایش).",
            schoolId: sid);

        TempData["Success"] = invalid > 0
            ? $"نمرات ثبت شد. {invalid} مورد نامعتبر (خارج از بازه یا دانش‌آموز نامربوط) نادیده گرفته شد."
            : "نمرات با موفقیت ثبت شد.";
        return RedirectToAction(nameof(EnterScores), new { id = exam.Id });
    }
}