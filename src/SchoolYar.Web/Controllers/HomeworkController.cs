using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;

namespace SchoolYar.Web.Controllers;

/// <summary>
/// ماژول تکالیف — سمت معلم/مدیر (Phase 3.5): تعریف، انتشار، تصحیح سریع،
/// انتشار نتایج و بازخورد عمومی. تحویل دانش‌آموزان در StudentPortalController است.
/// </summary>
[Authorize]
[HasPermission(Permissions.HomeworkManage)]
public class HomeworkController(
    SchoolYarDbContext db,
    INotificationDispatcher notifications,
    ICalendarSyncService calendarSync,
    IAuditService audit) : Controller
{
    private Guid? SchoolId => Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;
    private Guid? UserId => Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;
    private string ActiveRole => User.FindFirst("active_role")?.Value ?? "";

    /// <summary>پرسنل متعلق به کاربر واردشده — برای تعیین محدودهٔ تدریس معلم.</summary>
    private async Task<StaffMember?> MyStaffAsync()
    {
        var uid = UserId;
        if (uid is null) return null;
        return await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == uid && !s.IsDeleted);
    }

    /// <summary>گزینهٔ کلاس در فرم تکلیف.</summary>
    public sealed class ClassOption
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int GradeLevel { get; set; }
    }

    /// <summary>گزینهٔ درس در فرم تکلیف، همراه شناسهٔ کلاس‌هایی که در آن‌ها تدریس می‌شود (وابستگی درس↔کلاس).</summary>
    public sealed class SubjectOption
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public List<Guid> ClassroomIds { get; set; } = [];
    }

    public sealed class HomeworkForm
    {
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public Guid SubjectId { get; set; }
        public List<Guid> ClassroomIds { get; set; } = [];
        public List<Guid>? SelectedStudentIds { get; set; }
        public DateTime? DueAtLocal { get; set; }
        public decimal MaxScore { get; set; } = 20m;
        public bool AllowLateSubmission { get; set; } = true;
        public bool AllowResubmission { get; set; }
        public HomeworkResponseKind ResponseKind { get; set; } = HomeworkResponseKind.TextAndFile;
        public string? Rubric { get; set; }
        public string? ResourceLinks { get; set; }
    }

    public sealed class HomeworkRow
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string SubjectName { get; set; } = string.Empty;
        public HomeworkStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public DateTime? DueAtUtc { get; set; }
        public decimal MaxScore { get; set; }
        public int ClassroomCount { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    // ===================== فهرست =====================

    [HttpGet]
    public async Task<IActionResult> Index(string? status, Guid? subjectId, Guid? classroomId, string? search)
    {
        var query = db.Homeworks.AsNoTracking().Where(h => h.SchoolId == SchoolId);
        if (Enum.TryParse<HomeworkStatus>(status, true, out var st)) query = query.Where(h => h.Status == st);
        if (subjectId is Guid sid) query = query.Where(h => h.SubjectId == sid);
        if (classroomId is Guid cid) query = query.Where(h => h.ClassroomIdsCsv.Contains(cid.ToString()));
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(h => h.Title.Contains(search));

        var list = await query.OrderByDescending(h => h.CreatedAt)
            .Select(h => new HomeworkRow
            {
                Id = h.Id, Title = h.Title, SubjectName = h.Subject!.Name,
                Status = h.Status, StatusFa = HomeworkRules.ToFa(h.Status),
                DueAtUtc = h.DueAtUtc, MaxScore = h.MaxScore,
                ClassroomCount = h.ClassroomIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries).Length,
                CreatedAt = h.CreatedAt,
            }).ToListAsync();
        await FillFormBagsAsync();
        ViewData["FilterStatus"] = status;
        return View(list);
    }

    private async Task FillFormBagsAsync()
    {
        var sid = SchoolId;
        if (sid is null)
        {
            ViewData["Subjects"] = new List<SubjectOption>();
            ViewData["Classrooms"] = new List<ClassOption>();
            ViewData["TeacherScoped"] = false;
            return;
        }
        var staff = await MyStaffAsync();
        // معلم: فقط کلاس‌ها و دروس با تخصیص واقعی (برنامهٔ هفتگی). مدیر/کادر: همهٔ مدرسه از طریق صفحات فعلی.
        var teacherScoped = ActiveRole == AppRoles.Teacher && staff is not null;
        List<ClassOption> classrooms;
        List<SubjectOption> subjects;
        if (teacherScoped)
        {
            var slots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.TeacherStaffId == staff!.Id && !s.IsDeleted)
                .Select(s => new { s.ClassroomId, s.SubjectId }).Distinct().ToListAsync();
            var classIds = slots.Select(s => s.ClassroomId).Distinct().ToList();
            var subjectIds = slots.Select(s => s.SubjectId).Distinct().ToList();
            var classRows = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
                .Where(c => classIds.Contains(c.Id) && c.IsActive && !c.IsDeleted)
                .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
                .Select(c => new { c.Id, c.Name, c.GradeLevel }).ToListAsync();
            classrooms = classRows.Select(c => new ClassOption { Id = c.Id, Name = c.Name, GradeLevel = c.GradeLevel }).ToList();
            var subjectRows = await db.Subjects.IgnoreQueryFilters().AsNoTracking()
                .Where(s => subjectIds.Contains(s.Id) && s.IsActive && !s.IsDeleted)
                .Select(s => new { s.Id, s.Name }).ToListAsync();
            subjects = subjectRows.Select(s => new SubjectOption
            {
                Id = s.Id, Name = s.Name,
                ClassroomIds = slots.Where(x => x.SubjectId == s.Id).Select(x => x.ClassroomId).Distinct().ToList(),
            }).ToList();
        }
        else
        {
            var classRows = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.SchoolId == sid && c.IsActive && !c.IsDeleted)
                .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
                .Select(c => new { c.Id, c.Name, c.GradeLevel }).ToListAsync();
            classrooms = classRows.Select(c => new ClassOption { Id = c.Id, Name = c.Name, GradeLevel = c.GradeLevel }).ToList();
            var subjectRows = await db.Subjects.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.SchoolId == sid && s.IsActive && !s.IsDeleted)
                .Select(s => new { s.Id, s.Name }).ToListAsync();
            subjects = subjectRows.Select(s => new SubjectOption { Id = s.Id, Name = s.Name }).ToList();
        }
        ViewData["Classrooms"] = classrooms;
        ViewData["Subjects"] = subjects;
        ViewData["TeacherScoped"] = teacherScoped;
    }

    // ===================== ایجاد / ویرایش =====================

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await FillFormBagsAsync();
        return View("Form", new HomeworkForm());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(HomeworkForm form)
    {
        if (string.IsNullOrWhiteSpace(form.Title) || form.SubjectId == Guid.Empty || form.ClassroomIds.Count == 0)
        {
            TempData["Error"] = "عنوان، درس و حداقل یک کلاس الزامی است.";
            await FillFormBagsAsync();
            return View("Form", form);
        }
        var scopeError = await ValidateAssignmentScopeAsync(form.SubjectId, form.ClassroomIds);
        if (scopeError is not null)
        {
            TempData["Error"] = scopeError;
            await FillFormBagsAsync();
            return View("Form", form);
        }
        var hw = new Homework
        {
            SchoolId = SchoolId!.Value,
            Title = form.Title.Trim(),
            Description = form.Description,
            SubjectId = form.SubjectId,
            ClassroomIdsCsv = string.Join(",", form.ClassroomIds),
            SelectedStudentIdsCsv = form.SelectedStudentIds is { Count: > 0 } sel ? string.Join(",", sel) : null,
            DueAtUtc = form.DueAtLocal is DateTime due ? PersianDateHelper.JalaliToUtc(due) : null,
            MaxScore = form.MaxScore <= 0 ? 20m : form.MaxScore,
            AllowLateSubmission = form.AllowLateSubmission,
            AllowResubmission = form.AllowResubmission,
            ResponseKind = form.ResponseKind,
            Rubric = form.Rubric,
            ResourceLinksCsv = form.ResourceLinks,
            Status = HomeworkStatus.Draft,
            CreatedByUserId = UserId,
        };
        db.Homeworks.Add(hw);
        await db.SaveChangesAsync();
        await EnsureSubmissionsAsync(hw);
        await audit.LogAsync(nameof(Homework), hw.Id.ToString(), AuditAction.Create, summaryFa: $"تکلیف «{hw.Title}» ایجاد شد.");
        TempData["Success"] = "تکلیف ایجاد شد. برای دانش‌آموزان آن را منتشر کنید.";
        return RedirectToAction(nameof(Details), new { id = hw.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var hw = await db.Homeworks.IgnoreQueryFilters().FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == SchoolId && !h.IsDeleted);
        if (hw is null) return NotFound();
        if (!await CanManageHomeworkAsync(hw)) return Forbid();
        if (hw.Status is HomeworkStatus.Published or HomeworkStatus.Closed)
            TempData["Warning"] = "تکلیف منتشرشده؛ تغییر مهلت به‌صورت خودکار در تقویم منعکس می‌شود.";
        ViewData["HomeworkId"] = hw.Id;
        await FillFormBagsAsync();
        var form = new HomeworkForm
        {
            Title = hw.Title, Description = hw.Description, SubjectId = hw.SubjectId,
            ClassroomIds = hw.ClassroomIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList(),
            MaxScore = hw.MaxScore, AllowLateSubmission = hw.AllowLateSubmission,
            AllowResubmission = hw.AllowResubmission, ResponseKind = hw.ResponseKind,
            Rubric = hw.Rubric, ResourceLinks = hw.ResourceLinksCsv,
        };
        return View("Form", form);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, HomeworkForm form)
    {
        var hw = await db.Homeworks.IgnoreQueryFilters().FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == SchoolId && !h.IsDeleted);
        if (hw is null) return NotFound();
        if (!await CanManageHomeworkAsync(hw)) return Forbid();
        var scopeError = await ValidateAssignmentScopeAsync(form.SubjectId, form.ClassroomIds);
        if (scopeError is not null)
        {
            TempData["Error"] = scopeError;
            return RedirectToAction(nameof(Details), new { id });
        }
        hw.Title = form.Title.Trim();
        hw.Description = form.Description;
        hw.SubjectId = form.SubjectId;
        hw.ClassroomIdsCsv = string.Join(",", form.ClassroomIds);
        hw.SelectedStudentIdsCsv = form.SelectedStudentIds is { Count: > 0 } sel ? string.Join(",", sel) : null;
        if (form.DueAtLocal is DateTime due) hw.DueAtUtc = PersianDateHelper.JalaliToUtc(due);
        hw.MaxScore = form.MaxScore <= 0 ? 20m : form.MaxScore;
        hw.AllowLateSubmission = form.AllowLateSubmission;
        hw.AllowResubmission = form.AllowResubmission;
        hw.ResponseKind = form.ResponseKind;
        hw.Rubric = form.Rubric;
        hw.ResourceLinksCsv = form.ResourceLinks;
        await db.SaveChangesAsync();
        // مهلت جدید → انعکاس خودکار در تقویم
        await calendarSync.SyncHomeworkDeadlineAsync(hw.SchoolId, hw.Id, hw.Title, hw.DueAtUtc,
            hw.Status is HomeworkStatus.Published or HomeworkStatus.Closed, "Student,Parent");
        TempData["Success"] = "تکلیف به‌روزرسانی شد.";
        return RedirectToAction(nameof(Details), new { id });
    }
    // ===================== جزئیات و تصحیح =====================

    /// <summary>صفحهٔ تصحیح سریع: فهرست دانش‌آموزان، تفکیک تحویل‌شده/نشده، ثبت نمره و بازخورد.</summary>
    [HttpGet]
    public async Task<IActionResult> Details(Guid id)
    {
        var hw = await db.Homeworks.IgnoreQueryFilters()
            .Include(h => h.Subject)
            .FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == SchoolId && !h.IsDeleted);
        if (hw is null) return NotFound();
        if (!await CanManageHomeworkAsync(hw)) return Forbid();

        var students = await ResolveTargetStudentsAsync(hw);
        var submissions = await db.HomeworkSubmissions.AsNoTracking()
            .Where(s => s.HomeworkId == id)
            .ToDictionaryAsync(s => s.StudentId);
        SubmissionStatus St(Student st) => submissions.TryGetValue(st.Id, out var sub) ? sub.Status : SubmissionStatus.NotSubmitted;

        var rows = students.Select(st => new SubmissionRow
        {
            StudentId = st.Id,
            StudentName = st.FirstName + " " + st.LastName,
            PhotoUrl = $"/Files/Photo?ownerType=Student&ownerId={st.Id}&thumb=true",
            Status = St(st),
            StatusFa = HomeworkRules.ToFa(St(st)),
            TextAnswer = submissions.TryGetValue(st.Id, out var a) ? a.TextAnswer : null,
            SubmittedAtUtc = submissions.TryGetValue(st.Id, out var b) ? b.SubmittedAtUtc : null,
            IsLate = submissions.TryGetValue(st.Id, out var c) ? c.IsLate : false,
            Score = submissions.TryGetValue(st.Id, out var d) ? d.Score : null,
            Feedback = submissions.TryGetValue(st.Id, out var e) ? e.FeedbackPrivate : null,
            History = db.HomeworkSubmissionLogs.AsNoTracking()
                .Where(l => l.HomeworkId == id && l.StudentId == st.Id)
                .OrderByDescending(l => l.AtUtc)
                .Select(l => new HistoryRow { Action = l.Action, From = l.FromStatus, To = l.ToStatus, ScoreFrom = l.ScoreFrom, ScoreTo = l.ScoreTo, Note = l.Note, AtUtc = l.AtUtc })
                .ToList(),
        }).OrderBy(r => r.StudentName).ToList();

        ViewData["Homework"] = hw;
        ViewData["SubmittedCount"] = rows.Count(r => r.Status is SubmissionStatus.Submitted or SubmissionStatus.UnderReview or SubmissionStatus.Late or SubmissionStatus.Graded or SubmissionStatus.PublishedResult);
        ViewData["GradedCount"] = rows.Count(r => r.Score is not null);
        return View(rows);
    }

    public sealed class SubmissionRow
    {
        public Guid StudentId { get; set; }
        public string StudentName { get; set; } = string.Empty;
        public string PhotoUrl { get; set; } = string.Empty;
        public SubmissionStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public string? TextAnswer { get; set; }
        public DateTime? SubmittedAtUtc { get; set; }
        public bool IsLate { get; set; }
        public decimal? Score { get; set; }
        public string? Feedback { get; set; }
        public List<HistoryRow> History { get; set; } = [];
    }

    public sealed class HistoryRow
    {
        public string Action { get; set; } = string.Empty;
        public string? From { get; set; }
        public string? To { get; set; }
        public decimal? ScoreFrom { get; set; }
        public decimal? ScoreTo { get; set; }
        public string? Note { get; set; }
        public DateTime AtUtc { get; set; }
    }

    /// <summary>ثبت/تغییر نمره و بازخورد خصوصی (پیش‌نویس تا انتشار).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Grade(Guid id, Guid studentId, decimal? score, string? feedback)
    {
        var hw = await db.Homeworks.IgnoreQueryFilters().FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == SchoolId && !h.IsDeleted);
        var sub = await db.HomeworkSubmissions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.StudentId == studentId && s.HomeworkId == id && !s.IsDeleted);
        if (hw is null || sub is null) return NotFound();
        if (!await CanManageHomeworkAsync(hw)) return Forbid();
        if (score is decimal sc && (sc > hw.MaxScore || sc < 0)) { TempData["Error"] = "نمره باید بین ۰ و نمره کامل باشد."; return RedirectToAction(nameof(Details), new { id }); }

        var oldScore = sub.Score;
        var oldStatus = sub.Status.ToString();
        sub.Score = score;
        sub.FeedbackPrivate = feedback;
        sub.GradedByUserId = UserId;
        sub.GradedAtUtc = DateTime.UtcNow;
        if (sub.Status is SubmissionStatus.Submitted or SubmissionStatus.Late or SubmissionStatus.UnderReview)
            sub.Status = SubmissionStatus.Graded;

        db.HomeworkSubmissionLogs.Add(new HomeworkSubmissionLog
        {
            SchoolId = hw.SchoolId, HomeworkId = id, SubmissionId = sub.Id, StudentId = sub.StudentId,
            Action = "Graded", FromStatus = oldStatus, ToStatus = sub.Status.ToString(),
            ScoreFrom = oldScore, ScoreTo = score, Note = feedback, UserId = UserId,
        });
        await db.SaveChangesAsync();
        TempData["Success"] = "نمره ثبت شد (تا زمان انتشار نتیجه، برای دانش‌آموز قابل مشاهده نیست).";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>درخواست اصلاح از دانش‌آموز (بازگرداندن پاسخ).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestRevision(Guid id, Guid studentId, string reason)
    {
        var hwOwn = await db.Homeworks.IgnoreQueryFilters().FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == SchoolId && !h.IsDeleted);
        if (hwOwn is null || !await CanManageHomeworkAsync(hwOwn)) return Forbid();
        var sub = await db.HomeworkSubmissions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.StudentId == studentId && s.HomeworkId == id && !s.IsDeleted);
        if (sub is null) return NotFound();
        var oldStatus = sub.Status.ToString();
        sub.Status = SubmissionStatus.ReturnedForRevision;
        sub.RevisionRequestReason = reason;
        sub.ReturnedAtUtc = DateTime.UtcNow;
        db.HomeworkSubmissionLogs.Add(new HomeworkSubmissionLog
        {
            SchoolId = sub.SchoolId, HomeworkId = id, SubmissionId = sub.Id, StudentId = sub.StudentId,
            Action = "Returned", FromStatus = oldStatus, ToStatus = sub.Status.ToString(), Note = reason, UserId = UserId,
        });
        await db.SaveChangesAsync();
        await NotifyStudentAsync(sub.StudentId, MessageType.HomeworkReturned,
            "درخواست اصلاح تکلیف", $"«{sub.Homework!.Title}» به دلیل «{reason}» برای اصلاح بازگردانده شد.",
            $"/StudentPortal/Homework/{id}", $"hw-return-{sub.Id}-{DateTime.UtcNow:yyyyMMddHHmm}");
        TempData["Success"] = "پاسخ برای اصلاح بازگردانده شد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>انتشار نتایج: نمرات تصحیح‌شده برای دانش‌آموزان قابل مشاهده می‌شود + اعلان.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PublishResults(Guid id, string? publicFeedback)
    {
        var hw = await db.Homeworks.IgnoreQueryFilters().FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == SchoolId && !h.IsDeleted);
        if (hw is null) return NotFound();
        if (!await CanManageHomeworkAsync(hw)) return Forbid();
        var graded = await db.HomeworkSubmissions.IgnoreQueryFilters()
            .Where(s => s.HomeworkId == id && s.Score != null && s.Status == SubmissionStatus.Graded && !s.IsDeleted)
            .ToListAsync();
        foreach (var sub in graded)
        {
            sub.Status = SubmissionStatus.PublishedResult;
            sub.PublishedAtUtc = DateTime.UtcNow;
            db.HomeworkSubmissionLogs.Add(new HomeworkSubmissionLog
            {
                SchoolId = hw.SchoolId, HomeworkId = id, SubmissionId = sub.Id, StudentId = sub.StudentId,
                Action = "Published", FromStatus = SubmissionStatus.Graded.ToString(), ToStatus = sub.Status.ToString(),
                ScoreTo = sub.Score, UserId = UserId,
            });
            await NotifyStudentAsync(sub.StudentId, MessageType.HomeworkGraded,
                "نتیجه تکلیف منتشر شد",
                $"«{hw.Title}» تصحیح شد — نمره: {sub.Score} از {hw.MaxScore}.",
                $"/StudentPortal/Homework/{id}", $"hw-grade-{sub.Id}");
        }
        if (!string.IsNullOrWhiteSpace(publicFeedback)) hw.PublicFeedback = publicFeedback;
        await db.SaveChangesAsync();
        TempData["Success"] = $"نتیجه {graded.Count} پاسخ منتشر شد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>تغییر وضعیت تکلیف با گارد چرخهٔ حیات.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStatus(Guid id, HomeworkStatus target)
    {
        var hw = await db.Homeworks.IgnoreQueryFilters().FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == SchoolId && !h.IsDeleted);
        if (hw is null) return NotFound();
        if (!await CanManageHomeworkAsync(hw)) return Forbid();
        if (!HomeworkRules.CanTransition(hw.Status, target))
        {
            TempData["Error"] = $"انتقال از «{HomeworkRules.ToFa(hw.Status)}» به «{HomeworkRules.ToFa(target)}» مجاز نیست.";
            return RedirectToAction(nameof(Details), new { id });
        }
        hw.Status = target;
        if (target == HomeworkStatus.Published)
        {
            hw.PublishedAtUtc = DateTime.UtcNow;
            hw.PublishedByUserId = UserId;
            await EnsureSubmissionsAsync(hw);
            await NotifyClassAsync(hw, MessageType.HomeworkPublished, "تکلیف جدید",
                $"تکلیف «{hw.Title}» منتشر شد." + (hw.DueAtUtc is not null ? " لطفاً تا مهلت تحویل دهید." : ""),
                $"/StudentPortal/Homework/{id}", $"hw-pub-{hw.Id}");
        }
        await calendarSync.SyncHomeworkDeadlineAsync(hw.SchoolId, hw.Id, hw.Title, hw.DueAtUtc,
            target is HomeworkStatus.Published or HomeworkStatus.Closed, "Student,Parent");
        await db.SaveChangesAsync();
        TempData["Success"] = $"وضعیت تکلیف به «{HomeworkRules.ToFa(target)}» تغییر کرد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // ===================== کمک‌ها =====================

    /// <summary>اعتبارسنجی سمت سرور تخصیص: معلم فقط به کلاس‌ها و دروس با تخصیص واقعی خود (برنامهٔ هفتگی) بتواند تکلیف تخصیص دهد.</summary>
    private async Task<string?> ValidateAssignmentScopeAsync(Guid subjectId, List<Guid> classroomIds)
    {
        var staff = await MyStaffAsync();
        if (ActiveRole != AppRoles.Teacher || staff is null) return null; // مدیر/کادر: بدون محدودیت
        if (classroomIds.Count == 0) return "حداقل یک کلاس الزامی است.";
        var slots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staff.Id && !s.IsDeleted)
            .Select(s => new { s.ClassroomId, s.SubjectId }).Distinct().ToListAsync();
        var myClasses = slots.Select(s => s.ClassroomId).ToHashSet();
        if (classroomIds.Any(c => !myClasses.Contains(c)))
            return "یکی از کلاس‌های انتخاب‌شده در محدودهٔ تدریس شما نیست.";
        if (!slots.Any(s => s.SubjectId == subjectId && classroomIds.Contains(s.ClassroomId)))
            return "درس انتخاب‌شده در کلاس‌های انتخاب‌شده توسط شما تدریس نمی‌شود.";
        return null;
    }

    /// <summary>مالکیت تکلیف: معلم فقط تکالیف کلاس/درسِ خود را مدیریت کند؛ مدیر/کادر همهٔ تکالیف مدرسه را.</summary>
    private async Task<bool> CanManageHomeworkAsync(Homework hw)
    {
        var staff = await MyStaffAsync();
        if (ActiveRole != AppRoles.Teacher || staff is null) return true; // مدیر/کادر: بدون محدودیت
        var classIds = hw.ClassroomIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();
        return await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(s => s.TeacherStaffId == staff.Id && !s.IsDeleted
                && s.SubjectId == hw.SubjectId && classIds.Contains(s.ClassroomId));
    }

    private async Task EnsureSubmissionsAsync(Homework hw)
    {
        var students = await ResolveTargetStudentsAsync(hw);
        var existing = await db.HomeworkSubmissions.IgnoreQueryFilters()
            .Where(s => s.HomeworkId == hw.Id).Select(s => s.StudentId).ToListAsync();
        foreach (var st in students.Where(st => !existing.Contains(st.Id)))
            db.HomeworkSubmissions.Add(new HomeworkSubmission { SchoolId = hw.SchoolId, HomeworkId = hw.Id, StudentId = st.Id });
        await db.SaveChangesAsync();
    }

    /// <summary>دانش‌آموزان هدف: منتخب (اگر تعیین شده) وگرنه همهٔ دانش‌آموزان فعال کلاس‌های تکلیف.</summary>
    private async Task<List<Student>> ResolveTargetStudentsAsync(Homework hw)
    {
        var query = db.Students.IgnoreQueryFilters()
            .Where(s => s.SchoolId == hw.SchoolId && s.Status == StudentStatus.Active && !s.IsDeleted);
        if (!string.IsNullOrWhiteSpace(hw.SelectedStudentIdsCsv))
        {
            var ids = hw.SelectedStudentIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();
            return await query.Where(s => ids.Contains(s.Id)).ToListAsync();
        }
        var classIds = hw.ClassroomIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();
        return await query.Where(s => s.ClassroomId != null && classIds.Contains(s.ClassroomId!.Value)).ToListAsync();
    }

    private async Task NotifyClassAsync(Homework hw, MessageType type, string title, string body, string link, string dedupe)
    {
        var students = await ResolveTargetStudentsAsync(hw);
        var userIds = students.Select(s => s.UserId).Where(u => u is not null).Select(u => u!.Value).ToList();
        await notifications.NotifyAsync(hw.SchoolId, userIds, new NotificationMessage(type, title, body, link, dedupe));
    }

    private async Task NotifyStudentAsync(Guid studentId, MessageType type, string title, string body, string link, string dedupe)
    {
        var student = await db.Students.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == studentId && !s.IsDeleted);
        if (student?.UserId is Guid uid)
            await notifications.NotifyAsync(student.SchoolId, uid, new NotificationMessage(type, title, body, link, dedupe));
    }
}