using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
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
    IAuditService audit,
    SchoolYar.Web.Services.IEducationAccessService access,
    IFileStorage fileStorage) : Controller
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
        /// <summary>OR-06.3 TASK 01: تاریخ مهلت را به‌صورت «متن شمسی» بگیر — نه DateTime (چون model binder تاریخ شمسی را میلادی تفسیر می‌کرد و تحویل را اشتباه «با تأخیر» می‌ساخت).</summary>
        public string? DueDateJalali { get; set; }
        /// <summary>ساعت دقیق مهلت تحویل (OR-04 TASK 03 باقی‌مانده) — با DueDateJalali ترکیب می‌شود.</summary>
        public string? DueTime { get; set; }
        public decimal MaxScore { get; set; } = 20m;
        public bool AllowLateSubmission { get; set; } = true;
        public bool AllowResubmission { get; set; }
        public HomeworkResponseKind ResponseKind { get; set; } = HomeworkResponseKind.TextAndFile;
        public string? Rubric { get; set; }
        public string? ResourceLinks { get; set; }
        /// <summary>پیوست‌های ایجادشده همراه فرم (OR-04 TASK 03 باقی‌مانده) — پس از ایجاد تکلیف ذخیره می‌شوند.</summary>
        public List<IFormFile>? Attachments { get; set; }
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
        var query = db.Homeworks.AsNoTracking().Include(h => h.Subject).Where(h => h.SchoolId == SchoolId);
        if (Enum.TryParse<HomeworkStatus>(status, true, out var st)) query = query.Where(h => h.Status == st);
        if (subjectId is Guid sid) query = query.Where(h => h.SubjectId == sid);
        if (classroomId is Guid cid) query = query.Where(h => h.ClassroomIdsCsv.Contains(cid.ToString()));
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(h => h.Title.Contains(search));

        var entities = await query.OrderByDescending(h => h.CreatedAt).ToListAsync();
        // OR-06.1 TASK 01: سیاست واحد دسترسی — مالکیت تکلیف یا تدریس جفت (درس، کلاس) از سرویس مشترک
        var (isTeacher, staffId) = await access.GetTeacherScopeAsync(ActiveRole, UserId);
        if (isTeacher && staffId is not null)
        {
            var ids = await access.AccessibleHomeworkIdsAsync(ActiveRole, UserId);
            entities = entities.Where(h => ids.Contains(h.Id)).ToList();
        }
        var list = entities.Select(h => new HomeworkRow
        {
            Id = h.Id, Title = h.Title, SubjectName = h.Subject?.Name ?? string.Empty,
            Status = h.Status, StatusFa = HomeworkRules.ToFa(h.Status),
            DueAtUtc = h.DueAtUtc, MaxScore = h.MaxScore,
            ClassroomCount = h.ClassroomIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries).Length,
            CreatedAt = h.CreatedAt,
        }).ToList();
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
    [RequestSizeLimit(32 * 1024 * 1024)]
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
        // OR-06.3 TASK 01: اعتبارسنجی تاریخ/ساعت نامعتبر — رد پیام‌دار، نه «سکوت» یا تأخیر اشتباه
        if (!string.IsNullOrWhiteSpace(form.DueDateJalali) || !string.IsNullOrWhiteSpace(form.DueTime))
        {
            if (ResolveDueUtc(form.DueDateJalali, form.DueTime) is null)
            {
                TempData["Error"] = "تاریخ یا ساعت مهلت نامعتبر است. تاریخ شمسی را مانند 1405/10/12 و ساعت را مانند 14:30 وارد کنید.";
                await FillFormBagsAsync();
                return View("Form", form);
            }
        }
        var hw = new Homework
        {
            SchoolId = SchoolId!.Value,
            Title = form.Title.Trim(),
            Description = form.Description,
            SubjectId = form.SubjectId,
            ClassroomIdsCsv = string.Join(",", form.ClassroomIds),
            SelectedStudentIdsCsv = form.SelectedStudentIds is { Count: > 0 } sel ? string.Join(",", sel) : null,
            // OR-06.3 TASK 01: تاریخ مهلت از متن شمسی + ساعت → UTC واقعی (زیرساخت مشترک PersianDateHelper)
            DueAtUtc = ResolveDueUtc(form.DueDateJalali, form.DueTime),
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
        await SaveAttachmentsAsync(hw, form.Attachments);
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
            // OR-06.3 TASK 01: بازگردانی تاریخ شمسی + ساعت در فرم ویرایش (هم‌راستا با ورودی شمسی)
            DueDateJalali = hw.DueAtUtc is DateTime dueUtc ? PersianDateHelper.UtcToJalaliDay(dueUtc) : null,
            DueTime = hw.DueAtUtc is DateTime dueUtc2 ? PersianDateHelper.UtcToLocalTime(dueUtc2) : null,
        };
        return View("Form", form);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(32 * 1024 * 1024)]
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
        // OR-06.3 TASK 01: اعتبارسنجی تاریخ/ساعت نامعتبر — رد پیام‌دار، نه «سکوت» یا تأخیر اشتباه
        if (!string.IsNullOrWhiteSpace(form.DueDateJalali) || !string.IsNullOrWhiteSpace(form.DueTime))
        {
            if (ResolveDueUtc(form.DueDateJalali, form.DueTime) is null)
            {
                TempData["Error"] = "تاریخ یا ساعت مهلت نامعتبر است. تاریخ شمسی را مانند 1405/10/12 و ساعت را مانند 14:30 وارد کنید.";
                return RedirectToAction(nameof(Edit), new { id });
            }
        }
        hw.Title = form.Title.Trim();
        hw.Description = form.Description;
        hw.SubjectId = form.SubjectId;
        hw.ClassroomIdsCsv = string.Join(",", form.ClassroomIds);
        hw.SelectedStudentIdsCsv = form.SelectedStudentIds is { Count: > 0 } sel ? string.Join(",", sel) : null;
        // OR-06.3 TASK 01: تاریخ مهلت از متن شمسی + ساعت → UTC واقعی (زیرساخت مشترک)
        hw.DueAtUtc = ResolveDueUtc(form.DueDateJalali, form.DueTime);
        hw.MaxScore = form.MaxScore <= 0 ? 20m : form.MaxScore;
        hw.AllowLateSubmission = form.AllowLateSubmission;
        hw.AllowResubmission = form.AllowResubmission;
        hw.ResponseKind = form.ResponseKind;
        hw.Rubric = form.Rubric;
        hw.ResourceLinksCsv = form.ResourceLinks;
        await db.SaveChangesAsync();
        await SaveAttachmentsAsync(hw, form.Attachments);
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
        // OR-04 TASK 03 باقی‌مانده: پیوست‌های تکلیف (فایل‌های بارگذاری‌شده) در صفحهٔ جزئیات
        ViewData["Attachments"] = await db.Documents.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.OwnerType == DocumentOwnerType.Homework && d.OwnerId == id && !d.IsDeleted)
            .OrderByDescending(d => d.UploadedAt)
            .Select(d => new AttachmentRow { Id = d.Id, Title = d.Title, OriginalFileName = d.OriginalFileName, SizeBytes = d.SizeBytes, UploadedAtUtc = d.UploadedAt })
            .ToListAsync();
        return View(rows);
    }

    /// <summary>ردیف پیوست تکلیف در صفحهٔ جزئیات (OR-04 TASK 03 باقی‌مانده).</summary>
    public sealed class AttachmentRow
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string OriginalFileName { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public DateTime UploadedAtUtc { get; set; }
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
                // OR-07.2 TASK 07: کوتاه‌شناسه در متن — تکالیف هم‌نام قابل تفکیک نمایش داده شوند
                $"تکلیف «{hw.Title}» ({HomeworkRules.ShortCode(hw.Id)}) منتشر شد." + (hw.DueAtUtc is not null ? " لطفاً تا مهلت تحویل دهید." : ""),
                $"/StudentPortal/Homework/{id}", $"hw-pub-{hw.Id}");
        }
        await calendarSync.SyncHomeworkDeadlineAsync(hw.SchoolId, hw.Id, hw.Title, hw.DueAtUtc,
            target is HomeworkStatus.Published or HomeworkStatus.Closed, "Student,Parent");
        await db.SaveChangesAsync();
        TempData["Success"] = $"وضعیت تکلیف به «{HomeworkRules.ToFa(target)}» تغییر کرد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // ===================== تفویض صریح تصحیح (OR-06.2 TASK 01) =====================

    /// <summary>ردیف نمایش تفویض تصحیح برای یک تکلیف (فقط برای مدیر/کادر دارای مجوز).</summary>
    public sealed class DelegationRow
    {
        public Guid Id { get; set; }
        public string TeacherName { get; set; } = string.Empty;
        public string ReasonFa { get; set; } = string.Empty;
        public DateTime? ExpiresAtUtc { get; set; }
        public bool IsActive { get; set; }
        public bool IsEffective { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        // OR-07.1 TASK 01: نمایش صادرکننده و تاریخ ابطال در جدول تفویض
        /// <summary>صادرکنندهٔ تفویض (نام کاربری化管理ی).</summary>
        public string IssuedByNameFa { get; set; } = "—";
        /// <summary>تاریخ ابطال (UTC) — وقتی تفویض غیرفعال شده باشد.</summary>
        public DateTime? RevokedAtUtc { get; set; }
    }

    /// <summary>
    /// نمایش و مدیریت تفویض‌های تصحیح یک تکلیف (OR-06.2 TASK 01).
    /// فقط مدیر/کادرِ دارای مجوز <see cref="Permissions.HomeworkGradeDelegate"/> (Principal/DeputyEducation/SchoolAdmin).
    /// </summary>
    [HttpGet]
    [HasPermission(Permissions.HomeworkGradeDelegate)]
    public async Task<IActionResult> Delegations(Guid id)
    {
        var hw = await db.Homeworks.IgnoreQueryFilters().AsNoTracking()
            .Include(h => h.Subject)
            .FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == SchoolId && !h.IsDeleted);
        if (hw is null) return NotFound();
        if (!await CanManageHomeworkAsync(hw)) return Forbid();

        var now = DateTime.UtcNow;
        var raw = await db.HomeworkGradingDelegations.IgnoreQueryFilters().AsNoTracking()
            .Include(x => x.DelegateStaff)
            .Where(x => x.HomeworkId == id && x.SchoolId == SchoolId && !x.IsDeleted)
            .OrderByDescending(x => x.IsActive).ThenByDescending(x => x.CreatedAt)
            .ToListAsync();
        // OR-07.1 TASK 01: نام صادرکننده از AspNetUsers (یک درخواست تجمیعی — بدون N+1)
        var issuerIds = raw.Select(x => x.DelegatedByUserId).Distinct().ToList();
        var issuerNames = issuerIds.Count == 0 ? new Dictionary<Guid, string>()
            : (await db.Users.AsNoTracking().Where(u => issuerIds.Contains(u.Id))
                .Select(u => new { u.Id, Name = (u.FirstName ?? "") + " " + (u.LastName ?? "") }).ToListAsync())
                .Where(x => !string.IsNullOrWhiteSpace(x.Name))
                .ToDictionary(x => x.Id, x => x.Name.Trim());
        var delegs = raw.Select(x => new DelegationRow
        {
            Id = x.Id,
            TeacherName = x.DelegateStaff == null ? "—" : x.DelegateStaff.FirstName + " " + x.DelegateStaff.LastName,
            ReasonFa = x.ReasonFa,
            ExpiresAtUtc = x.ExpiresAtUtc,
            IsActive = x.IsActive,
            IsEffective = x.IsActive && (x.ExpiresAtUtc == null || x.ExpiresAtUtc > now),
            CreatedAtUtc = x.CreatedAt,
            IssuedByNameFa = issuerNames.TryGetValue(x.DelegatedByUserId, out var nm) ? nm : "—",
            RevokedAtUtc = x.IsActive ? null : x.UpdatedAt,
        }).ToList();

        var teachers = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == SchoolId && !s.IsDeleted && s.IsActive && s.Position == StaffPosition.Teacher)
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new { s.Id, Name = s.FirstName + " " + s.LastName }).ToListAsync();

        ViewData["Homework"] = hw;
        ViewData["Delegations"] = delegs;
        ViewData["TeacherOptions"] = teachers.Select(t => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(t.Name, t.Id.ToString())).ToList();
        ViewData["Title"] = $"تفویض تصحیح — {hw.Title}";
        return View();
    }

    /// <summary>
    /// ثبت تفویض صریح تصحیح برای یک تکلیف (OR-06.2 TASK 01).
    /// اعتبارسنجی سمت سرور: معلم باید فعال و از همان مدرسه باشد، دلیل الزامی؛ هر ثبت در Audit می‌آید.
    /// </summary>
    [HttpPost]
    [HasPermission(Permissions.HomeworkGradeDelegate)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DelegateGrading(Guid id, Guid delegateStaffId, string? reasonFa,
        string? expiresJalali = null, string? expiresTime = null)
    {
        var hw = await db.Homeworks.IgnoreQueryFilters()
            .FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == SchoolId && !h.IsDeleted);
        if (hw is null) return NotFound();
        if (!await CanManageHomeworkAsync(hw)) return Forbid();

        if (delegateStaffId == Guid.Empty || string.IsNullOrWhiteSpace(reasonFa))
        {
            TempData["Error"] = "انتخاب معلم تفویض‌گیرنده و ثبت دلیل الزامی است.";
            return RedirectToAction(nameof(Delegations), new { id });
        }
        var staff = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == delegateStaffId && s.SchoolId == SchoolId
                                      && !s.IsDeleted && s.IsActive && s.Position == StaffPosition.Teacher);
        if (staff is null)
        {
            TempData["Error"] = "فقط معلم فعال همان مدرسه می‌تواند تفویض تصحیح دریافت کند.";
            return RedirectToAction(nameof(Delegations), new { id });
        }

        // OR-06.3 TASK 02: مهلت اعتبار اختیاری (تاریخ شمسی + ساعت) — از زیرساخت مشترک تاریخ TASK 01
        DateTime? expiresUtc = null;
        if (!string.IsNullOrWhiteSpace(expiresJalali) || !string.IsNullOrWhiteSpace(expiresTime))
        {
            if (!PersianDateHelper.TryJalaliDateTimeToUtc(expiresJalali, expiresTime, out var exUtc))
            {
                TempData["Error"] = "تاریخ/ساعت مهلت تفویض نامعتبر است. مانند 1405/10/15 و 23:59 وارد کنید.";
                return RedirectToAction(nameof(Delegations), new { id });
            }
            if (exUtc <= DateTime.UtcNow)
            {
                TempData["Error"] = "مهلت تفویض باید در آینده باشد.";
                return RedirectToAction(nameof(Delegations), new { id });
            }
            expiresUtc = exUtc;
        }

        // تفویض‌های فعال قبلی برای همین جفت (تکلیف، معلم) غیرفعال می‌شوند (سابقه حفظ؛ Audit برای هر تغییر)
        var now = DateTime.UtcNow;
        var previousActive = await db.HomeworkGradingDelegations.IgnoreQueryFilters()
            .Where(x => x.HomeworkId == id && x.DelegateStaffId == delegateStaffId
                        && !x.IsDeleted && x.IsActive
                        && (x.ExpiresAtUtc == null || x.ExpiresAtUtc > now))
            .ToListAsync();
        foreach (var p in previousActive) { p.IsActive = false; p.UpdatedAt = now; }

        var deleg = new HomeworkGradingDelegation
        {
            SchoolId = SchoolId!.Value,
            HomeworkId = id,
            DelegateStaffId = delegateStaffId,
            DelegatedByUserId = UserId ?? Guid.Empty,
            ReasonFa = reasonFa.Trim(),
            IsActive = true,
            ExpiresAtUtc = expiresUtc,
        };
        db.HomeworkGradingDelegations.Add(deleg);
        await db.SaveChangesAsync();
        var expiresNote = expiresUtc is DateTime eTxt
            ? $" — مهلت: {PersianDateHelper.ToJalaliDateTimeString(eTxt)}"
            : "";
        await audit.LogAsync(nameof(HomeworkGradingDelegation), deleg.Id.ToString(), AuditAction.Create,
            summaryFa: $"تفویض تصحیح تکلیف «{hw.Title}» به {staff.FirstName} {staff.LastName} — دلیل: {deleg.ReasonFa}{expiresNote}.",
            schoolId: SchoolId);
        TempData["Success"] = $"تفویض تصحیح برای «{staff.FirstName} {staff.LastName}» ثبت شد (Audit ثبت شد).";
        return RedirectToAction(nameof(Delegations), new { id });
    }

    /// <summary>ابطال تفویض تصحیح (Audit + حفظ سابقه؛ رکورد نرم‌غیرفعال).</summary>
    [HttpPost]
    [HasPermission(Permissions.HomeworkGradeDelegate)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeDelegation(Guid delegationId)
    {
        var deleg = await db.HomeworkGradingDelegations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == delegationId && x.SchoolId == SchoolId && !x.IsDeleted);
        if (deleg is null) return NotFound();
        var hw = await db.Homeworks.IgnoreQueryFilters().FirstOrDefaultAsync(h => h.Id == deleg.HomeworkId && h.SchoolId == SchoolId && !h.IsDeleted);
        if (hw is null) return NotFound();
        if (!await CanManageHomeworkAsync(hw)) return Forbid();

        if (deleg.IsActive)
        {
            deleg.IsActive = false;
            deleg.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await audit.LogAsync(nameof(HomeworkGradingDelegation), deleg.Id.ToString(), AuditAction.StatusChange,
                summaryFa: $"تفویض تصحیح تکلیف «{hw.Title}» ابطال شد.", schoolId: SchoolId);
            TempData["Success"] = "تفویض تصحیح ابطال شد.";
        }
        else
        {
            TempData["Warning"] = "این تفویض از قبل ابطال شده است.";
        }
        return RedirectToAction(nameof(Delegations), new { id = deleg.HomeworkId });
    }

    // ===================== OR-07.1 TASK 01: ابزار شناسایی و اصلاح تاریخ‌های نامعتبر تکالیف =====================

    /// <summary>ردیف نمایش یک تکلیف با مهلت مشکوک (برای ابزار اصلاح مدیر).</summary>
    public sealed class DueDateIssueRow
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string SubjectName { get; set; } = string.Empty;
        public DateTime? RawDueAtUtc { get; set; }
        public string RawDueDisplayFa { get; set; } = string.Empty;
        public string ReasonFa { get; set; } = string.Empty;
        public HomeworkStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        /// <summary>پیش‌نمایش کاندیدای تبدیل: اگر سال شمسی بود → میلادی معقول پیشنهادی (فقط برای نمایش، بدون اعمال خودکار).</summary>
        public string? SuggestedFromJalaliGuess { get; set; }
    }

    /// <summary>
    /// OR-07.1 TASK 01: صفحهٔ ابزار شناسایی تکالیف با مهلت نامعتبر (شناسهٔ سال شمسی به‌جای میلادی).
    /// فقط مدیر مدرسه (مجوز SchoolManage). بدون حدس‌زدن تاریخ صحیح — مدیر باید تاریخ معتبر وارد کند.
    /// </summary>
    [HttpGet]
    [HasPermission(Permissions.SchoolManage)]
    public async Task<IActionResult> DueDateRepair()
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var raws = await db.Homeworks.IgnoreQueryFilters().AsNoTracking()
            .Include(h => h.Subject)
            .Where(h => h.SchoolId == sid && !h.IsDeleted && h.DueAtUtc != null)
            .OrderByDescending(h => h.CreatedAt)
            .Select(h => new { h.Id, h.Title, SubjectName = h.Subject != null ? h.Subject.Name : "", h.DueAtUtc, h.Status })
            .ToListAsync();
        var issues = raws.Where(x => HomeworkRules.IsSuspiciousDueDate(x.DueAtUtc))
            .Select(x => new DueDateIssueRow
            {
                Id = x.Id, Title = x.Title, SubjectName = x.SubjectName,
                RawDueAtUtc = x.DueAtUtc,
                RawDueDisplayFa = x.DueAtUtc?.ToString("yyyy-MM-dd HH:mm") ?? "—",
                ReasonFa = HomeworkRules.SuspiciousDueDateReason(x.DueAtUtc),
                Status = x.Status, StatusFa = HomeworkRules.ToFa(x.Status),
                // پیش‌نمایش کمکی (فقط نمایش): اگر سال در بازهٔ شمسی بود، تاریخ شمسیِ همان مقدار میلادی را نشان می‌دهد
                SuggestedFromJalaliGuess = x.DueAtUtc is DateTime d && d.Year >= 1300 && d.Year <= 1500
                    ? $"اگر مدیر تأیید کند که «{d:yyyy/MM/dd HH:mm}» به‌عنوان تاریخ شمسی مدنظر بوده: " +
                      $"با وارد کردن همان تاریخ در فیلد شمسی، میلادی معقول متناظر ثبت می‌شود."
                    : null,
            }).ToList();
        ViewData["Issues"] = issues;
        ViewData["Title"] = "اصلاح تاریخ‌های نامعتبر تکالیف";
        return View();
    }

    /// <summary>
    /// OR-07.1 TASK 01: اصلاح کنترل‌شدهٔ مهلت یک تکلیف مشکوک — با وارد کردن تاریخ شمسی معتبر یا «حذف مهلت».
    /// ورودی نامعتبر رد پیام‌دار؛ Audit با قبل → بعد؛ بدون حدس‌زدن خودکار.
    /// </summary>
    [HttpPost]
    [HasPermission(Permissions.SchoolManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RepairDueDate(Guid id, string? newDueJalali, string? newDueTime, string? noteFa, bool confirmed = false)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var hw = await db.Homeworks.IgnoreQueryFilters()
            .FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == sid && !h.IsDeleted);
        if (hw is null) return NotFound();
        if (!HomeworkRules.IsSuspiciousDueDate(hw.DueAtUtc))
        {
            TempData["Error"] = "مهلت این تکلیف مشکوک/نامعتبر نیست؛ نیازی به اصلاح این ابزار نیست.";
            return RedirectToAction(nameof(DueDateRepair));
        }
        // OR-07.2 TASK 07: اصلاح فقط با «تأیید صریح مدیر» (تیک‌گرفتن چک‌باکس تأیید) پذیرفته می‌شود.
        if (!confirmed)
        {
            TempData["Error"] = "برای اصلاح، ابتدا «تأیید صریح مدیر» را تیک بزنید — این ابزار بدون تأیید، تاریخ را حدس نمی‌زند و تغییر نمی‌دهد.";
            return RedirectToAction(nameof(DueDateRepair));
        }

        var beforeUtc = hw.DueAtUtc;
        DateTime? newUtc = null;
        if (!string.IsNullOrWhiteSpace(newDueJalali))
        {
            if (!PersianDateHelper.TryJalaliDateTimeToUtc(newDueJalali, newDueTime, out var parsed))
            {
                TempData["Error"] = "تاریخ/ساعت اصلاحی معتبر نیست. لطفاً تاریخ شمسی مثل 1405/10/12 و ساعت مثل 14:30 وارد کنید (یا برای حذف مهلت، فیلد را خالی بگذارید).";
                return RedirectToAction(nameof(DueDateRepair));
            }
            newUtc = parsed;
        }

        hw.DueAtUtc = newUtc;
        await db.SaveChangesAsync();
        // انعکاس در تقویم (همگام‌سازی همان رویداد — بدون تکرار)
        await calendarSync.SyncHomeworkDeadlineAsync(hw.SchoolId, hw.Id, hw.Title, hw.DueAtUtc,
            hw.Status is HomeworkStatus.Published or HomeworkStatus.Closed, "Student,Parent");
        var beforeText = beforeUtc is DateTime bd ? bd.ToString("yyyy-MM-dd HH:mm") : "—";
        var afterText = newUtc is DateTime nd ? nd.ToString("yyyy-MM-dd HH:mm") : "— (مهلت حذف شد)";
        await audit.LogAsync(nameof(Homework), hw.Id.ToString(), AuditAction.Update,
            summaryFa: $"OR-07.1: اصلاح مهلت مشکوک تکلیف «{hw.Title}» از «{beforeText}» به «{afterText}»" +
                       (string.IsNullOrWhiteSpace(noteFa) ? "" : $" — یادداشت مدیر: {noteFa.Trim()}") +
                       (beforeUtc is DateTime b2 ? $" (نشانهٔ قبلی: {HomeworkRules.SuspiciousDueDateReason(b2)})" : ""),
            schoolId: sid);
        TempData["Success"] = "مهلت تکلیف اصلاح شد (Audit ثبت شد) و در تقویم همگام‌سازی شد.";
        return RedirectToAction(nameof(DueDateRepair));
    }

    // ===================== کمک‌ها =====================

    /// <summary>
    /// OR-06.3 TASK 01: حل «تاریخ شمسی + ساعت» مهلت به UTC واقعی — از زیرساخت مشترک
    /// <see cref="PersianDateHelper.TryJalaliDateTimeToUtc"/> (ارقام فارسی/عربی، اعتبارسنجی روز و کبیسه).
    /// ورودی خالی (نه تاریخ و نه ساعت) = null (بدون مهلت). ورودی پرِ نامعتبر = null (نشانهٔ رد؛ در Create/Edit
    /// با پیام فارسی خطا می‌شود، تا تاریخ شمسی به‌اشتباه میلادی تفسیر و «با تأخیر» اعلام نشود).
    /// </summary>
    private static DateTime? ResolveDueUtc(string? dueDateJalali, string? dueTime)
    {
        if (string.IsNullOrWhiteSpace(dueDateJalali) && string.IsNullOrWhiteSpace(dueTime)) return null;
        return PersianDateHelper.TryJalaliDateTimeToUtc(dueDateJalali, dueTime, out var utc) ? utc : null;
    }

    /// <summary>
    /// ذخیرهٔ پیوست‌های ایجادشده همراه فرم تکلیف (OR-04 TASK 03 باقی‌مانده).
    /// اعتبارسنجی پسوند/حجم مطابق سیاست مدارک سامانه؛ ذخیره از طریق IFileStorage موجود.
    /// </summary>
    private async Task SaveAttachmentsAsync(Homework hw, List<IFormFile>? files)
    {
        if (files is null || SchoolId is not Guid sid) return;
        var saved = 0;
        foreach (var file in files)
        {
            if (file.Length == 0) continue;
            if (!DocumentRules.IsExtensionAllowed(file.FileName))
            {
                TempData["Error"] = $"پیوست «{file.FileName}» رد شد (پسوند مجاز نیست).";
                continue;
            }
            const long maxBytes = 8 * 1024 * 1024;
            if (file.Length > maxBytes)
            {
                TempData["Error"] = $"پیوست «{file.FileName}» بیش از ۸ مگابایت است.";
                continue;
            }
            await using var fs = file.OpenReadStream();
            var stored = await fileStorage.SaveAsync(fs, file.FileName, "documents/" + DocumentOwnerType.Homework, sid, maxBytes);
            db.Documents.Add(new Document
            {
                SchoolId = sid,
                OwnerType = DocumentOwnerType.Homework,
                OwnerId = hw.Id,
                Title = Path.GetFileNameWithoutExtension(file.FileName),
                StoredFileName = stored.RelativePath,
                OriginalFileName = file.FileName,
                ContentType = stored.ContentType,
                SizeBytes = stored.SizeBytes,
                Sha256 = stored.Sha256,
                UploadedByUserId = UserId,
                UploadedAt = DateTime.UtcNow,
                Version = 1,
            });
            saved++;
        }
        if (saved > 0)
        {
            await db.SaveChangesAsync();
            await audit.LogAsync(nameof(Document), hw.Id.ToString(), AuditAction.Create,
                summaryFa: $"{saved} پیوست برای تکلیف «{hw.Title}» بارگذاری شد.");
        }
    }

    /// <summary>اعتبارسنجی سمت سرور تخصیص — واگذاری به سیاست مشترک دسترسی آموزشی (TASK 01: درس باید در «همهٔ» کلاس‌های انتخاب‌شده تدریس شود؛ اشتراک نه اجتماع).</summary>
    private Task<string?> ValidateAssignmentScopeAsync(Guid subjectId, List<Guid> classroomIds)
        => access.ValidateHomeworkAssignmentAsync(ActiveRole, UserId, subjectId, classroomIds);

    /// <summary>مالکیت تکلیف — واگذاری به سیاست مشترک دسترسی آموزشی (TASK 02): معلم فقط تکالیف کلاس/درس خود؛ مدیر/کادر همهٔ مدرسه.</summary>
    private Task<bool> CanManageHomeworkAsync(Homework hw)
        => access.CanManageHomeworkAsync(ActiveRole, UserId, hw);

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