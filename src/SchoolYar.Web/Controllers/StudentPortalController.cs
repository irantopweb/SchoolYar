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
public class StudentPortalController(SchoolYarDbContext db, SchoolYar.Web.Services.IBellScheduleService bellSchedule) : Controller
{
    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    /// <summary>مسیر قدیمی پرتال دانش‌آموز — به داشبورد جدید هدایت می‌شود (Phase 4 §10).</summary>
    [HttpGet]
    public IActionResult Index() => RedirectToAction(nameof(Dashboard));

    /// <summary>
    /// OR-08.1 TASK 00-2: صفحهٔ فارسی «منبع در دسترس نیست» با وضعیت HTTP 404 و مسیر بازگشت —
    /// پیام یکسان برای منبع ناموجود و غیرقابل‌دسترس (بدون افشای وجود منابع محرمانه).
    /// </summary>
    private IActionResult ResourceNotFoundView()
    {
        Response.StatusCode = 404;
        return View("~/Views/Shared/ResourceNotFound.cshtml");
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

        // OR-06 TASK 03/04: زنگ جاری/بعدی از ساعت‌بندی واقعی مدرسه (بدون عدد ثابت ۷ صبح / ۹۰ دقیقه)
        var bellNow = await bellSchedule.GetNowAsync(student.SchoolId, null, engineDay, today);
        // OR-06.1 TASK 02: همان الگوی مؤثر/وضعیت‌ها در پنل دانش‌آموز نیز اعمال می‌شود (منبع مشترک)
        var dayPattern = await bellSchedule.GetDayPatternAsync(student.SchoolId, null, engineDay, today);
        var nowClock = PersianDateHelper.UtcToLocal(DateTime.UtcNow).TimeOfDay;
        static string Hm(TimeSpan t) => $"{t.Hours:00}:{t.Minutes:00}";
        foreach (var ts in todaySlots)
        {
            var w = BellScheduleResolver.LessonWindow(dayPattern.Rows, ts.PeriodIndex);
            ts.StartFa = w is null ? "" : Hm(w.Value.Start);
            ts.EndFa = w is null ? "" : Hm(w.Value.End);
            var st = BellScheduleTimingRules.LessonState(dayPattern.Rows, ts.PeriodIndex, nowClock, isHoliday: dayPattern.IsHoliday);
            ts.StatusFa = LessonTimeStateFa.ToFa(st);
            ts.StatusClass = LessonTimeStateFa.BadgeClass(st);
        }
        var dayWin = BellScheduleTimingRules.DayWindow(dayPattern.Rows);
        ViewData["DayWindowFa"] = dayWin is null ? null : $"{Hm(dayWin.Value.Start)} تا {Hm(dayWin.Value.End)}";
        var currentPeriod = bellNow.CurrentPeriod ?? -1;
        var current = todaySlots.FirstOrDefault(s => s.PeriodIndex == currentPeriod);
        var upcoming = currentPeriod > 0
            ? todaySlots.FirstOrDefault(s => s.PeriodIndex > currentPeriod)
            : (bellNow.NextPeriod is int np ? todaySlots.FirstOrDefault(s => s.PeriodIndex >= np) : null);

        var homeworksRaw = await (from sub in db.HomeworkSubmissions.AsNoTracking()
                                  join hw in db.Homeworks.AsNoTracking() on sub.HomeworkId equals hw.Id
                                  where sub.StudentId == student.Id && (hw.Status == HomeworkStatus.Published || hw.Status == HomeworkStatus.Closed) && !hw.IsDeleted
                                  select new HomeworkRow { Id = hw.Id, Title = hw.Title, Subject = hw.Subject!.Name, DueAtUtc = hw.DueAtUtc, Status = sub.Status, StatusFa = HomeworkRules.ToFa(sub.Status), Score = sub.Status == SubmissionStatus.PublishedResult ? sub.Score : null }).ToListAsync();
        // OR-07.1 TASK 01: اولویت واقعی (باز فوری → باز آینده → انجام‌شده) به‌جای mere مهلت؛ انجام‌شده‌ها در انتها
        var nowUtcForOrder = DateTime.UtcNow;
        var orderMap = HomeworkRules.SortForStudent(homeworksRaw.Select(h => (h.Id, h.Status, h.DueAtUtc)), nowUtcForOrder)
            .Select((r, idx) => (r.Id, idx)).ToDictionary(x => x.Id, x => x.idx);
        var homeworks = homeworksRaw.OrderBy(h => orderMap.TryGetValue(h.Id, out var ord) ? ord : int.MaxValue).Take(10).ToList();
        ViewData["HomeworksOpen"] = homeworks.Where(h => HomeworkRules.NeedsStudentAction(h.Status)).ToList();
        ViewData["HomeworksDone"] = homeworks.Where(h => HomeworkRules.IsSubmittedOrDone(h.Status)).ToList();

        var announcements = await db.Messages.AsNoTracking()
            .Where(m => m.RecipientUserId == uid)
            .OrderByDescending(m => m.CreatedAt)
            .Select(m => new AnnouncementRow { Title = m.Title, Body = m.Body, CreatedAt = m.CreatedAt, LinkUrl = m.LinkUrl, TypeFa = MessageTypeFa.ToFa(m.Type) })
            .Take(6).ToListAsync();
        // OR-07.2.4 TASK 02: اعتبارسنجی لینک اعلان‌ها — اعلان تاریخی حفظ می‌شود؛ لینک شکسته نمایش داده نمی‌شود
        var annLinkCache = new Dictionary<string, SchoolYar.Web.Services.NotificationLinkValidator.Result>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in announcements.Where(a => !string.IsNullOrWhiteSpace(a.LinkUrl)))
        {
            if (!annLinkCache.ContainsKey(a.LinkUrl!))
                annLinkCache[a.LinkUrl!] = await SchoolYar.Web.Services.NotificationLinkValidator.ValidateAsync(db, a.LinkUrl, student.SchoolId);
        }
        foreach (var a in announcements)
        {
            if (string.IsNullOrWhiteSpace(a.LinkUrl)) continue;
            var v = annLinkCache[a.LinkUrl!];
            a.LinkUrl = v.SafeLinkUrl;
            a.LinkInvalid = v.IsInvalid;
        }

        // Phase 3.1: نمرات و کلاس‌های مجازی دانش‌آموز
        // TASK 06: نمرات فقط سال تحصیلی جاری را نشان دهند؛ نمرات تاریخی سال‌های قبل به‌عنوان نمرات سال جاری نمایش داده نشوند.
        // OR-04 TASK 06 باقی‌مانده: برچسب سال/نوبت هر نمره + پیام «نبود نمره در سال جاری».
        var displayYearId = await SchoolYar.Web.Services.AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, student.SchoolId, db);
        ViewData["DisplayYearId"] = displayYearId;
        ViewData["DisplayYearTitle"] = displayYearId is Guid dyId
            ? await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().Where(y => y.Id == dyId).Select(y => y.Title).FirstOrDefaultAsync()
            : null;
        var recentGrades = await (from sc in db.Scores.AsNoTracking()
                                  join e in db.Exams.AsNoTracking() on sc.ExamId equals e.Id
                                  where sc.StudentId == student.Id && e.Status == ExamStatus.Published
                                  where displayYearId == null || e.AcademicYearId == displayYearId
                                  select new GradeRow { Subject = e.Subject, Exam = e.Title, Score = sc.ScoreValue, Max = e.MaxScore, YearFa = e.AcademicYear!.Title, TermFa = PortalRules.TermFa(e.Type) })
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
        // OR-08.2 TASK 05: فقط توصیه‌های مشاوره‌ای که صریحاً برای همین دانش‌آموز منتشر شده‌اند (نه یادداشت محرمانه، نه توصیهٔ والد/معلم)
        ViewData["CounselingRecommendations"] = await db.CounselingRecommendations.IgnoreQueryFilters().AsNoTracking()
            .Include(r => r.Case)
            .Where(r => r.SchoolId == student.SchoolId && !r.IsDeleted && !r.IsRevoked
                        && r.Audience == CounselingAudience.Student
                        && r.Case!.StudentId == student.Id && !r.Case.IsDeleted)
            .OrderByDescending(r => r.PublishedAtUtc).Take(10).ToListAsync();
        return View();
    }

    // ===================== Phase 3.2 §4: کلاس‌های من و صفحهٔ اختصاصی درس =====================

    /// <summary>کارت درس‌ها از برنامهٔ هفتگی: معلم، جلسهٔ بعد، تکالیف باز، محتوای جدید.</summary>
    [HttpGet]
    public async Task<IActionResult> Classes()
    {
        var student = await MyStudentAsync();
        if (student is null) return View("NoProfile");
        if (student.ClassroomId is not Guid cid) return View();

        var slots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.ClassroomId == cid && !s.IsDeleted)
            .Select(s => new { s.DayOfWeek, s.PeriodIndex, s.SubjectId, SubjectName = s.Subject!.Name, Teacher = s.TeacherStaff == null ? null : s.TeacherStaff.FirstName + " " + s.TeacherStaff.LastName })
            .ToListAsync();
        var todayLocal = PersianDateHelper.TodayInTimeZone();
        var todayEngineDay = ((int)todayLocal.DayOfWeek + 1) % 7;
        var todayBell = await bellSchedule.GetNowAsync(student.SchoolId, null, todayEngineDay, todayLocal);
        var currentPeriodNow = todayBell.CurrentPeriod ?? 99;

        var subjectIds = slots.Select(s => s.SubjectId).Distinct().ToList();
        var hwOpen = await db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.StudentId == student.Id && (s.Status == SubmissionStatus.NotSubmitted || s.Status == SubmissionStatus.Draft))
            .Select(s => s.HomeworkId).ToListAsync();
        var publishedHw = await db.Homeworks.IgnoreQueryFilters().AsNoTracking()
            .Where(h => !h.IsDeleted && subjectIds.Contains(h.SubjectId)
                        && (h.Status == HomeworkStatus.Published || h.Status == HomeworkStatus.Closed))
            .Select(h => new { h.Id, h.SubjectId }).ToListAsync();

        var rows = slots.GroupBy(s => s.SubjectId).Select(g =>
        {
            var subjectId = g.Key;
            var next = g.Where(s => s.DayOfWeek > todayEngineDay || (s.DayOfWeek == todayEngineDay && s.PeriodIndex > currentPeriodNow))
                       .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodIndex).FirstOrDefault();
            var openCount = publishedHw.Count(h => h.SubjectId == subjectId && hwOpen.Contains(h.Id));
            var newContent = db.LearningContents.IgnoreQueryFilters().Count(c => !c.IsDeleted && c.SubjectId == subjectId && c.Status == LearningContentStatus.Published);
            return new SubjectCardRow
            {
                SubjectId = subjectId,
                SubjectName = g.First().SubjectName,
                Teacher = g.First().Teacher,
                WeeklyHours = g.Count(),
                NextSession = next is null ? null : $"{PersianDateHelper.DayOfWeekFa((DayOfWeek)((next.DayOfWeek + 6) % 7))} — زنگ {next.PeriodIndex}",
                OpenHomeworks = openCount,
                NewContents = newContent,
            };
        }).OrderBy(r => r.SubjectName).ToList();

        ViewData["Subjects"] = rows;
        return View();
    }

    /// <summary>دانش‌آموز متعلق به کاربر وارد‌شده (از لینک Student.UserId).</summary>
    private async Task<Student?> MyStudentAsync()
    {
        var uid = UserId;
        return uid is null ? null : await db.Students.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == uid && !s.IsDeleted);
    }

    /// <summary>صفحهٔ اختصاصی درس — تب‌ها با دادهٔ واقعی یا وضعیت خالی.</summary>
    [HttpGet]
    public async Task<IActionResult> Subject(Guid id, string tab = "overview")
    {
        var student = await MyStudentAsync();
        if (student is null) return View("NoProfile");
        var subject = await db.Subjects.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted);
        if (subject is null) return NotFound();

        ViewData["Subject"] = subject;
        ViewData["Tab"] = tab;
        var cid = student.ClassroomId;

        if (cid is Guid classroomId)
        {
            ViewData["Slots"] = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.ClassroomId == classroomId && s.SubjectId == id && !s.IsDeleted)
                .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodIndex)
                .Select(s => new { s.DayOfWeek, s.PeriodIndex, Teacher = s.TeacherStaff == null ? null : s.TeacherStaff.FirstName + " " + s.TeacherStaff.LastName })
                .ToListAsync();
            ViewData["VirtualSessions"] = await db.VirtualClassSessions.IgnoreQueryFilters().AsNoTracking()
                .Where(v => v.ClassroomId == classroomId && v.SubjectId == id && !v.IsDeleted
                            && v.Status != VirtualSessionStatus.Ended && v.Status != VirtualSessionStatus.Cancelled)
                .OrderBy(v => v.ScheduledStartUtc).Take(5)
                .Select(v => new { v.Id, v.Title, v.ScheduledStartUtc, StatusFa = VirtualClassServer.ToFa(v.Status), Badge = VirtualClassServer.BadgeClass(v.Status) })
                .ToListAsync();
        }

        var subjectName = subject.Name;
        var subjectHwRaw = await (from hw in db.Homeworks.IgnoreQueryFilters().AsNoTracking()
                                  join sub in db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
                                      on hw.Id equals sub.HomeworkId into subs
                                  from sub in subs.DefaultIfEmpty()
                                  where hw.SubjectId == id && !hw.IsDeleted
                                        && hw.Status != HomeworkStatus.Draft && hw.Status != HomeworkStatus.Scheduled
                                        && (sub == null || sub.StudentId == student.Id)
                                  select new SubjectHomeworkRow
                                  {
                                      Id = hw.Id, Title = hw.Title, DueAtUtc = hw.DueAtUtc,
                                      DueAtJalali = HomeworkRules.DueDisplayFa(hw.DueAtUtc),
                                      Status = sub == null ? SubmissionStatus.NotSubmitted : sub.Status,
                                      StatusFa = sub == null ? HomeworkRules.ToFa(SubmissionStatus.NotSubmitted) : HomeworkRules.ToFa(sub.Status),
                                      Score = sub != null && sub.Status == SubmissionStatus.PublishedResult ? sub.Score : null,
                                  }).ToListAsync();
        // OR-07.1 TASK 01: مرتب‌سازی اولویت‌دار (باز-فوری → باز آینده → انجام‌شده)
        var subjectOrder = HomeworkRules.SortForStudent(subjectHwRaw.Select(h => (h.Id, h.Status, h.DueAtUtc)), DateTime.UtcNow)
            .Select((r, idx) => (r.Id, idx)).ToDictionary(x => x.Id, x => x.idx);
        ViewData["Homeworks"] = subjectHwRaw.OrderBy(h => subjectOrder.TryGetValue(h.Id, out var so) ? so : int.MaxValue).Take(15).ToList();

        ViewData["Contents"] = await db.LearningContents.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SubjectId == id && !c.IsDeleted && c.Status == LearningContentStatus.Published
                        && (c.AccessEndsAtUtc == null || c.AccessEndsAtUtc > DateTime.UtcNow))
            .OrderBy(c => c.OrderIndex).Take(20)
            .Select(c => new { c.Title, c.Chapter, c.Description, c.MaterialLinksCsv, c.SessionNumber })
            .ToListAsync();

        // TASK 06: سال انتخاب‌شده در سربرگ + فقط نتایج منتشرشده (نمرهٔ پیش‌نویس برای دانش‌آموز قابل مشاهده نیست)
        var displayYearId = await SchoolYar.Web.Services.AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, student.SchoolId, db);
        // OR-04 TASK 06 باقی‌مانده: عنوان سال نمایشی برای پیام «نبود نمره در سال جاری».
        ViewData["DisplayYearTitle"] = displayYearId is Guid dyIdS
            ? await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().Where(y => y.Id == dyIdS).Select(y => y.Title).FirstOrDefaultAsync()
            : null;
        ViewData["Exams"] = await db.Exams.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.Subject == subjectName && !e.IsDeleted && e.Status == ExamStatus.Published && (cid == null || e.ClassroomId == cid)
                && (displayYearId == null || e.AcademicYearId == displayYearId))
            .OrderByDescending(e => e.Date).Take(6)
            .Select(e => new { e.Title, DateJalali = PersianDateHelper.ToJalaliString(e.Date), e.MaxScore })
            .ToListAsync();

        // OR-04 TASK 06 باقی‌مانده: برچسب سال/نوبت هر نمره در نمای درس.
        ViewData["Grades"] = await (from sc in db.Scores.IgnoreQueryFilters().AsNoTracking()
                                    join e in db.Exams.IgnoreQueryFilters().AsNoTracking() on sc.ExamId equals e.Id
                                    where sc.StudentId == student.Id && e.Subject == subjectName && !e.IsDeleted && e.Status == ExamStatus.Published
                                        && (displayYearId == null || e.AcademicYearId == displayYearId)
                                    select new { e.Title, sc.ScoreValue, e.MaxScore, YearFa = e.AcademicYear!.Title, TermFa = PortalRules.TermFa(e.Type) }).Take(10).ToListAsync();

        ViewData["Feedback"] = await (from sub in db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
                                      join hw in db.Homeworks.IgnoreQueryFilters().AsNoTracking() on sub.HomeworkId equals hw.Id
                                      where sub.StudentId == student.Id && hw.SubjectId == id
                                            && sub.Status == SubmissionStatus.PublishedResult && !hw.IsDeleted
                                      select new { hw.Title, sub.Score, hw.MaxScore, sub.FeedbackPrivate }).Take(6).ToListAsync();
        return View();
    }

    public sealed class SubjectCardRow
    {
        public Guid SubjectId { get; set; }
        public string SubjectName { get; set; } = string.Empty;
        public string? Teacher { get; set; }
        public int WeeklyHours { get; set; }
        public string? NextSession { get; set; }
        public int OpenHomeworks { get; set; }
        public int NewContents { get; set; }
    }

    public sealed class SubjectHomeworkRow
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        /// <summary>OR-07.1 TASK 01: مهلت واقعی (UTC) برای مرتب‌سازی اولویت‌دار (نمایش به DueAtJalali).</summary>
        public DateTime? DueAtUtc { get; set; }
        public string DueAtJalali { get; set; } = string.Empty;
        public SubmissionStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public decimal? Score { get; set; }
    }

    public sealed class SlotRow { public int PeriodIndex { get; set; } public string Subject { get; set; } = string.Empty; public string? Teacher { get; set; }
        /// <summary>ساعت واقعی و وضعیت زنگ از الگوی مؤثر مدرسه (OR-06.1 TASK 02).</summary>
        public string StartFa { get; set; } = string.Empty;
        public string EndFa { get; set; } = string.Empty;
        public string StatusFa { get; set; } = string.Empty;
        public string StatusClass { get; set; } = "status-info";
    }
    public sealed class HomeworkRow { public Guid Id { get; set; } public string Title { get; set; } = string.Empty; public string Subject { get; set; } = string.Empty; public DateTime? DueAtUtc { get; set; } public SubmissionStatus Status { get; set; } public string StatusFa { get; set; } = string.Empty; public decimal? Score { get; set; } }
    // OR-07.2.4 TASK 02: LinkInvalid — لینک اعلان نامعتبر (منبع حذف/دردسترس نیست)
    public sealed class AnnouncementRow { public string Title { get; set; } = string.Empty; public string Body { get; set; } = string.Empty; public DateTime CreatedAt { get; set; } public string? LinkUrl { get; set; } public string TypeFa { get; set; } = string.Empty; public bool LinkInvalid { get; set; } }
    public sealed class GradeRow { public string Subject { get; set; } = string.Empty; public string Exam { get; set; } = string.Empty; public decimal Score { get; set; } public decimal Max { get; set; } public string? YearFa { get; set; } public string? TermFa { get; set; } }
    public sealed class VirtualRow { public Guid Id { get; set; } public string Title { get; set; } = string.Empty; public DateTime ScheduledStartUtc { get; set; } public VirtualSessionStatus Status { get; set; } public string StatusFa { get; set; } = string.Empty; }

    // ===================== OR-07.1 TASK 04: جلسات اولیا–معلم (دیدهٔ دانش‌آموز — فقط محتوای قابل انتشار) =====================

    public sealed class StudentMeetingRow
    {
        public Guid Id { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public string Badge { get; set; } = string.Empty;
        public string ModeFa { get; set; } = string.Empty;
        public DateTime? ScheduledStartUtc { get; set; }
        public string ScheduledStartFa { get; set; } = "—";
        public string TeacherNameFa { get; set; } = "—";
        /// <summary>خلاصهٔ قابل انتشار برای خانواده (نه یادداشت داخلی مدرسه).</summary>
        public string? SharedSummaryFa { get; set; }
        public string? OutcomeFa { get; set; }
        public string? FollowUpActionsFa { get; set; }
    }

    /// <summary>
    /// OR-07.1 TASK 04: دانش‌آموز فقط اطلاعات قابل انتشار جلسات را می‌بیند.
    /// یادداشت داخلی مدرسه (InternalNoteFa)، یادداشت والد (ParentNote) و یادداشت پاسخ (ResponseNote) هرگز نمایش داده نمی‌شوند.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Meetings()
    {
        var uid = UserId;
        var student = uid is null ? null : await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid);
        if (student is null) return View("NoProfile");

        var raw = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Include(m => m.TeacherStaff)
            .Where(m => m.StudentId == student.Id && m.SchoolId == student.SchoolId && !m.IsDeleted)
            .OrderByDescending(m => m.RequestedAtUtc)
            .Take(30)
            .ToListAsync();

        ViewData["Meetings"] = raw.Select(m => new StudentMeetingRow
        {
            Id = m.Id,
            StatusFa = ParentMeetingRequest.ToFa(m.Status),
            Badge = ParentMeetingRequest.BadgeClass(m.Status),
            ModeFa = ParentMeetingRequest.ModeFa(m.Mode),
            ScheduledStartUtc = m.ScheduledStartUtc,
            ScheduledStartFa = m.ScheduledStartUtc is DateTime d ? PersianDateHelper.ToJalaliDateTimeString(d) : "—",
            TeacherNameFa = m.TeacherStaff is null ? "—" : m.TeacherStaff.FirstName + " " + m.TeacherStaff.LastName,
            // فقط فیلدهای قابل انتشار — InternalNoteFa/ParentNote/ResponseNote هرگز
            SharedSummaryFa = m.Status == ParentMeetingStatus.Completed ? m.SharedSummaryFa : null,
            OutcomeFa = m.Status == ParentMeetingStatus.Completed ? m.OutcomeFa : null,
            FollowUpActionsFa = m.Status == ParentMeetingStatus.Completed ? m.FollowUpActionsFa : null,
        }).ToList();
        return View();
    }

    // ===================== تکالیف من =====================

    [HttpGet]
    public async Task<IActionResult> Homework(Guid? id)
    {
        // رفع ایراد: /StudentPortal/Homework/{id} باید جزئیات تکلیف را نشان دهد نه فهرست را
        if (id is not null) return RedirectToAction(nameof(HomeworkDetails), new { id });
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
        var hw = await db.Homeworks.AsNoTracking().Include(h => h.Subject).FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == student.SchoolId && !h.IsDeleted);
        // OR-08.1 TASK 00-2: منبع حذف‌شده یا غیرقابل‌دسترس → صفحهٔ فارسی و مسیر بازگشت؛
        // پیام یکسان برای «ناموجود» و «غیرمجاز/تخصیص‌نیافته» (بدون افشای وجود منابع محرمانه).
        if (hw is null) return ResourceNotFoundView();
        var sub = await db.HomeworkSubmissions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.HomeworkId == id && s.StudentId == student.Id);
        if (sub is null) return ResourceNotFoundView();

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

        // کلاس و معلم دانش‌آموز (برای نمایش کامل جزئیات تکلیف)
        string? classroomName = null;
        string? teacherName = null;
        if (student.ClassroomId is Guid scid)
        {
            classroomName = await db.Classrooms.AsNoTracking()
                .Where(c => c.Id == scid && !c.IsDeleted)
                .Select(c => c.Name).FirstOrDefaultAsync();
            teacherName = await db.ScheduleSlots.AsNoTracking()
                .Where(s => s.ClassroomId == scid && s.SubjectId == hw.SubjectId && !s.IsDeleted && s.TeacherStaff != null)
                .Select(s => s.TeacherStaff.FirstName + " " + s.TeacherStaff.LastName)
                .FirstOrDefaultAsync();
        }
        if (string.IsNullOrWhiteSpace(teacherName))
            teacherName = await db.StaffMembers.AsNoTracking()
                .Where(s => s.UserId == hw.CreatedByUserId && !s.IsDeleted)
                .Select(s => s.FirstName + " " + s.LastName).FirstOrDefaultAsync();

        ViewData["Homework"] = hw;
        ViewData["Submission"] = sub;
        ViewData["MyAttachments"] = myAttachments;
        ViewData["TeacherAttachments"] = teacherAttachments;
        ViewData["ClassroomName"] = classroomName;
        ViewData["TeacherName"] = teacherName;
        ViewData["CanSubmit"] = HomeworkRules.CanSubmit(hw, sub.Status, DateTime.UtcNow);
        // OR-07.1 TASK 01: سیاست یکپارچهٔ «ذخیرهٔ پیش‌نویس» (UI و سرور از یک قاعده)
        ViewData["CanSaveDraft"] = HomeworkRules.CanSaveDraft(hw, sub.Status);
        return View();
    }

    /// <summary>ذخیره پیش‌نویس یا تحویل نهایی پاسخ (متن + فایل).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<IActionResult> SubmitHomework(Guid id, string? textAnswer, IFormFile? attachment, IFormFile[]? attachments, bool isDraft)
    {
        var uid = UserId;
        var student = uid is null ? null : await db.Students.FirstOrDefaultAsync(s => s.UserId == uid);
        if (student is null) return View("NoProfile");
        var hw = await db.Homeworks.IgnoreQueryFilters().FirstOrDefaultAsync(h => h.Id == id && h.SchoolId == student.SchoolId && !h.IsDeleted);
        var sub = await db.HomeworkSubmissions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.HomeworkId == id && s.StudentId == student.Id);
        if (hw is null || sub is null) return ResourceNotFoundView();

        // OR-07.1 TASK 01: سیاست یکپارچهٔ UI و سرور — پیش‌نویس هم قاعدهٔ خودش را دارد (نه «همیشه مجاز»)
        if (isDraft)
        {
            if (!HomeworkRules.CanSaveDraft(hw, sub.Status))
            {
                TempData["Error"] = "در وضعیت فعلی امکان ذخیرهٔ پیش‌نویس وجود ندارد (پس از تحویل نهایی، تغییر پاسخ فقط با درخواست اصلاح معلم ممکن است).";
                return RedirectToAction(nameof(HomeworkDetails), new { id });
            }
        }
        else if (!HomeworkRules.CanSubmit(hw, sub.Status, DateTime.UtcNow))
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
            // OR-07.2 TASK 07: فقط ReturnedForRevision «ارسال مجدد» است؛ Late تحویل نهایی محسوب می‌شود
            // (و دیگر CanSubmit برای Late مجاز نیست، پس به اینجا هم نمی‌رسد).
            var isResubmit = sub.Status == SubmissionStatus.ReturnedForRevision;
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

        // پیوست‌ها: تک‌فایل (سازگار با فرم قبلی) + چندفایل (Phase 3.2 §4)
        var allFiles = new List<IFormFile>();
        if (attachment is { Length: > 0 } single) allFiles.Add(single);
        if (attachments is not null) allFiles.AddRange(attachments.Where(a => a.Length > 0));
        foreach (var file in allFiles.Take(5))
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
