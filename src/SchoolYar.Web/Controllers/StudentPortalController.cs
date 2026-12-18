using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

/// <summary>پنل دانش‌آموز: نمرات، حضور و برنامه هفتگی خود دانش‌آموز.</summary>
[Authorize]
public class StudentPortalController(SchoolYarDbContext db) : Controller
{
    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var uid = UserId;
        var student = uid is null ? null : await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid);
        if (student is null) return View("NoProfile");

        var model = new ParentChildDetailViewModel
        {
            StudentId = student.Id,
            FullName = student.FirstName + " " + student.LastName,
            FileNumber = student.FileNumber,
            ClassName = student.Classroom == null ? null : student.Classroom.Name,
        };

        var grades = await (from sc in db.Scores.AsNoTracking()
                            join e in db.Exams.AsNoTracking() on sc.ExamId equals e.Id
                            where sc.StudentId == student.Id
                            select new ParentGradeRow { Subject = e.Subject, ExamTitle = e.Title, Score = sc.ScoreValue, MaxScore = e.MaxScore }).ToListAsync();
        model.Grades = grades;
        if (grades.Count > 0)
            model.AverageScore = PortalRules.AverageFrom20(grades.Select(g => (g.Score, g.MaxScore)));

        var att = await db.AttendanceRecords.AsNoTracking().Where(a => a.StudentId == student.Id)
            .GroupBy(a => a.Status.ToString()).Select(g => new { g.Key, C = g.Count() }).ToListAsync();
        model.PresentCount = att.Where(x => x.Key == "Present").Sum(x => x.C);
        model.LateCount = att.Where(x => x.Key == "Late").Sum(x => x.C);
        model.AbsentCount = att.Where(x => x.Key == "Absent").Sum(x => x.C);

        if (student.ClassroomId is Guid cid)
        {
            model.Schedule = await db.ScheduleSlots.AsNoTracking()
                .Where(s => s.ClassroomId == cid)
                .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodIndex)
                .Select(s => new ParentScheduleRow { Day = s.DayOfWeek, Period = s.PeriodIndex, Subject = s.Subject.Name })
                .ToListAsync();
        }
        return View(model);
    }

    // ===================== Phase 3: داشبورد =====================

    /// <summary>داشبورد دانش‌آموز: برنامه امروز، کلاس فعلی/بعدی، تکالیف و اطلاعیه‌ها.</summary>
    [HttpGet]
    public async Task<IActionResult> Dashboard()
    {
        var uid = UserId;
        var student = uid is null ? null : await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid);
        if (student is null) return View("NoProfile");

        var today = PersianDateHelper.TodayInTimeZone();
        int engineDay = ((int)today.DayOfWeek + 1) % 7; // شنبه=0 … جمعه=6

        var todaySlots = student.ClassroomId is Guid cid
            ? await db.ScheduleSlots.AsNoTracking()
                .Where(s => s.ClassroomId == cid && s.DayOfWeek == engineDay)
                .OrderBy(s => s.PeriodIndex)
                .Select(s => new SlotRow { PeriodIndex = s.PeriodIndex, Subject = s.Subject!.Name, Teacher = s.TeacherStaff == null ? null : s.TeacherStaff.FirstName + " " + s.TeacherStaff.LastName })
                .ToListAsync()
            : [];

        var currentPeriod = EstimateCurrentPeriod(DateTime.UtcNow);
        var current = todaySlots.FirstOrDefault(s => s.PeriodIndex == currentPeriod);
        var upcoming = todaySlots.FirstOrDefault(s => s.PeriodIndex > currentPeriod);

        var homeworks = await (from sub in db.HomeworkSubmissions.AsNoTracking()
                               join hw in db.Homeworks.AsNoTracking() on sub.HomeworkId equals hw.Id
                               where sub.StudentId == student.Id && (hw.Status == HomeworkStatus.Published || hw.Status == HomeworkStatus.Closed) && !hw.IsDeleted
                               orderby hw.DueAtUtc
                               select new HomeworkRow { Id = hw.Id, Title = hw.Title, Subject = hw.Subject!.Name, DueAtUtc = hw.DueAtUtc, Status = sub.Status, StatusFa = HomeworkRules.ToFa(sub.Status), Score = sub.Status == SubmissionStatus.PublishedResult ? sub.Score : null }).Take(10).ToListAsync();

        var announcements = await db.Messages.AsNoTracking()
            .Where(m => m.RecipientUserId == uid)
            .OrderByDescending(m => m.CreatedAt)
            .Select(m => new AnnouncementRow { Title = m.Title, Body = m.Body, CreatedAt = m.CreatedAt, LinkUrl = m.LinkUrl, TypeFa = MessageTypeFa.ToFa(m.Type) })
            .Take(6).ToListAsync();

        // Phase 3.1: نمرات و کلاس‌های مجازی دانش‌آموز
        var recentGrades = await (from sc in db.Scores.AsNoTracking()
                                  join e in db.Exams.AsNoTracking() on sc.ExamId equals e.Id
                                  where sc.StudentId == student.Id
                                  select new GradeRow { Subject = e.Subject, Exam = e.Title, Score = sc.ScoreValue, Max = e.MaxScore })
                                  .Take(8).ToListAsync();
        var myVirtual = student.ClassroomId is Guid vcid2
            ? await db.VirtualClassSessions.AsNoTracking()
                .Where(v => v.ClassroomId == vcid2 && !v.IsDeleted
                            && (v.Status == VirtualSessionStatus.Scheduled || v.Status == VirtualSessionStatus.WaitingForTeacher || v.Status == VirtualSessionStatus.Live))
                .OrderBy(v => v.ScheduledStartUtc).Take(3)
                .Select(v => new VirtualRow { Id = v.Id, Title = v.Title ?? v.Classroom!.Name, ScheduledStartUtc = v.ScheduledStartUtc, Status = v.Status, StatusFa = VirtualClassServer.ToFa(v.Status) })
                .ToListAsync()
            : [];

        ViewData["Student"] = student;
        ViewData["TodaySlots"] = todaySlots;
        ViewData["RecentGrades"] = recentGrades;
        ViewData["MyVirtual"] = myVirtual;
        ViewData["CurrentSlot"] = current;
        ViewData["UpcomingSlot"] = upcoming;
        ViewData["Homeworks"] = homeworks;
        ViewData["Announcements"] = announcements;
        ViewData["TodayFa"] = PersianDateHelper.ToJalaliString(today);
        return View();
    }

    public sealed class SlotRow { public int PeriodIndex { get; set; } public string Subject { get; set; } = string.Empty; public string? Teacher { get; set; } }
    public sealed class HomeworkRow { public Guid Id { get; set; } public string Title { get; set; } = string.Empty; public string Subject { get; set; } = string.Empty; public DateTime? DueAtUtc { get; set; } public SubmissionStatus Status { get; set; } public string StatusFa { get; set; } = string.Empty; public decimal? Score { get; set; } }
    public sealed class AnnouncementRow { public string Title { get; set; } = string.Empty; public string Body { get; set; } = string.Empty; public DateTime CreatedAt { get; set; } public string? LinkUrl { get; set; } public string TypeFa { get; set; } = string.Empty; }
    public sealed class GradeRow { public string Subject { get; set; } = string.Empty; public string Exam { get; set; } = string.Empty; public decimal Score { get; set; } public decimal Max { get; set; } }
    public sealed class VirtualRow { public Guid Id { get; set; } public string Title { get; set; } = string.Empty; public DateTime ScheduledStartUtc { get; set; } public VirtualSessionStatus Status { get; set; } public string StatusFa { get; set; } = string.Empty; }

    /// <summary>تخمین زنگ جاری از ساعت محلی مدرسه (ساده، بدون وابستگی به برنامه‌ریزی).</summary>
    private static int EstimateCurrentPeriod(DateTime utcNow)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time");
        var local = TimeZoneInfo.ConvertTimeFromUtc(utcNow.Kind == DateTimeKind.Utc ? utcNow : DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), tz);
        if (local.Hour < 7 || local.Hour >= 18) return -1;
        var minutes = (local.Hour - 7) * 60 + local.Minute;
        return Math.Clamp(minutes / 90 + 1, 1, 8);
    }
    // ===================== تکالیف من =====================

    [HttpGet]
    public async Task<IActionResult> Homework()
    {
        var uid = UserId;
        var student = uid is null ? null : await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid);
        if (student is null) return View("NoProfile");

        var rows = await (from sub in db.HomeworkSubmissions.AsNoTracking()
                          join hw in db.Homeworks.AsNoTracking() on sub.HomeworkId equals hw.Id
                          where sub.StudentId == student.Id && !hw.IsDeleted
                                && hw.Status != HomeworkStatus.Draft && hw.Status != HomeworkStatus.Scheduled
                          orderby hw.DueAtUtc
                          select new StudentHomeworkRow
                          {
                              Id = hw.Id, Title = hw.Title, SubjectName = hw.Subject!.Name,
                              DueAtUtc = hw.DueAtUtc, MaxScore = hw.MaxScore,
                              Status = sub.Status, StatusFa = HomeworkRules.ToFa(sub.Status),
                              Score = sub.Status == SubmissionStatus.PublishedResult ? sub.Score : null,
                              Feedback = sub.Status == SubmissionStatus.PublishedResult ? sub.FeedbackPrivate : null,
                          }).ToListAsync();
        return View(rows);
    }

    public sealed class StudentHomeworkRow
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string SubjectName { get; set; } = string.Empty;
        public DateTime? DueAtUtc { get; set; }
        public decimal MaxScore { get; set; }
        public SubmissionStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public decimal? Score { get; set; }
        public string? Feedback { get; set; }
    }

    [HttpGet]
    public async Task<IActionResult> HomeworkDetails(Guid id)
    {
        var uid = UserId;
        var student = uid is null ? null : await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid);
        if (student is null) return View("NoProfile");
        var hw = await db.Homeworks.AsNoTracking().FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == student.SchoolId && !h.IsDeleted);
        if (hw is null) return NotFound();
        var sub = await db.HomeworkSubmissions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.HomeworkId == id && s.StudentId == student.Id);
        if (sub is null) return NotFound("این تکلیف به شما تخصیص نیافته است.");

        // پیوست‌های پاسخ دانش‌آموز (نشانه submission:<id>) + پیوست‌های معلم
        var marker = "submission:" + sub.Id;
        var myAttachments = await db.Documents.AsNoTracking()
            .Where(d => d.OwnerType == DocumentOwnerType.Homework && d.OwnerId == id
                        && d.Description != null && d.Description.StartsWith(marker) && !d.IsDeleted)
            .Select(d => new { d.Id, d.Title, d.OriginalFileName }).ToListAsync();
        var teacherAttachments = await db.Documents.AsNoTracking()
            .Where(d => d.OwnerType == DocumentOwnerType.Homework && d.OwnerId == id
                        && (d.Description == null || !d.Description.StartsWith("submission:")) && !d.IsDeleted)
            .Select(d => new { d.Id, d.Title, d.OriginalFileName }).ToListAsync();

        ViewData["Homework"] = hw;
        ViewData["Submission"] = sub;
        ViewData["MyAttachments"] = myAttachments;
        ViewData["TeacherAttachments"] = teacherAttachments;
        ViewData["CanSubmit"] = HomeworkRules.CanSubmit(hw, sub.Status, DateTime.UtcNow);
        return View();
    }

    /// <summary>ذخیره پیش‌نویس یا تحویل نهایی پاسخ (متن + فایل).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<IActionResult> SubmitHomework(Guid id, string? textAnswer, IFormFile? attachment, bool isDraft)
    {
        var uid = UserId;
        var student = uid is null ? null : await db.Students.FirstOrDefaultAsync(s => s.UserId == uid);
        if (student is null) return View("NoProfile");
        var hw = await db.Homeworks.IgnoreQueryFilters().FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == student.SchoolId && !h.IsDeleted);
        var sub = await db.HomeworkSubmissions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.HomeworkId == id && s.StudentId == student.Id);
        if (hw is null || sub is null) return NotFound();

        if (!isDraft && !HomeworkRules.CanSubmit(hw, sub.Status, DateTime.UtcNow))
        {
            TempData["Error"] = "در وضعیت فعلی امکان تحویل وجود ندارد.";
            return RedirectToAction(nameof(HomeworkDetails), new { id });
        }
        if (!isDraft && hw.ResponseKind is HomeworkResponseKind.Text or HomeworkResponseKind.TextAndFile
            && string.IsNullOrWhiteSpace(textAnswer))
        {
            TempData["Error"] = "برای این تکلیف پاسخ متنی الزامی است.";
            return RedirectToAction(nameof(HomeworkDetails), new { id });
        }

        var now = DateTime.UtcNow;
        if (isDraft)
        {
            sub.DraftAnswer = textAnswer;
            if (sub.Status == SubmissionStatus.NotSubmitted) sub.Status = SubmissionStatus.Draft;
        }
        else
        {
            var isResubmit = sub.Status is SubmissionStatus.ReturnedForRevision or SubmissionStatus.Late;
            sub.TextAnswer = textAnswer;
            sub.DraftAnswer = null;
            sub.FirstSubmittedAtUtc ??= now;
            sub.SubmittedAtUtc = now;
            sub.IsLate = HomeworkRules.IsLate(hw, now);
            sub.Status = sub.IsLate ? SubmissionStatus.Late : SubmissionStatus.Submitted;
            if (isResubmit) sub.ResubmissionCount++;
            db.HomeworkSubmissionLogs.Add(new HomeworkSubmissionLog
            {
                SchoolId = student.SchoolId, HomeworkId = id, SubmissionId = sub.Id, StudentId = student.Id,
                Action = isResubmit ? "Resubmitted" : "Submitted",
                ToStatus = sub.Status.ToString(), Note = sub.IsLate ? "تحویل دیرهنگات" : null, UserId = uid,
            });
        }

        if (attachment is { Length: > 0 } file)
        {
            if (!DocumentRules.IsExtensionAllowed(file.FileName))
            { TempData["Error"] = "پسوند فایل پیوست مجاز نیست."; return RedirectToAction(nameof(HomeworkDetails), new { id }); }
            if (file.Length > 8 * 1024 * 1024)
            { TempData["Error"] = "حجم پیوست بیش از ۸ مگابایت است."; return RedirectToAction(nameof(HomeworkDetails), new { id }); }
            await using var fs = file.OpenReadStream();
            var storage = HttpContext.RequestServices.GetRequiredService<SchoolYar.Infrastructure.Services.IFileStorage>();
            var stored = await storage.SaveAsync(fs, file.FileName, "documents/Homework", student.SchoolId, 8 * 1024L * 1024);
            db.Documents.Add(new Document
            {
                SchoolId = student.SchoolId, OwnerType = DocumentOwnerType.Homework, OwnerId = id,
                Title = $"پاسخ — {student.FirstName} {student.LastName}",
                StoredFileName = stored.RelativePath, OriginalFileName = file.FileName,
                ContentType = stored.ContentType, SizeBytes = stored.SizeBytes, Sha256 = stored.Sha256,
                UploadedByUserId = uid, UploadedAt = now,
                Description = "submission:" + sub.Id, Version = 1,
            });
        }

        await db.SaveChangesAsync();
        TempData["Success"] = isDraft ? "پیش‌نویس ذخیره شد." : (sub.IsLate ? "پاسخ با تأخیر تحویل شد." : "پاسخ با موفقیت تحویل شد.");
        return RedirectToAction(nameof(HomeworkDetails), new { id });
    }
}
