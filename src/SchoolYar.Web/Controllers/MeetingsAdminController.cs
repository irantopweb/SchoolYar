using System.Security.Claims;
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
/// OR-07.1 TASK 04 — مرکز مدیریت جلسات اولیا و مربیان (دیدهٔ مدیر مدرسه):
/// مشاهده درخواست‌ها، جلسات آینده، جلسات انجام‌شده و پیگیری‌های معوق،
/// فیلتر سال/کلاس/معلم/دانش‌آموز/وضعیت، و ثبت درخواست جلسهٔ سمت مدرسه.
/// </summary>
[Authorize]
[HasPermission(Permissions.ScheduleView)]
public class MeetingsAdminController(
    SchoolYarDbContext db,
    IAuditService auditService,
    ICalendarSyncService calendarSync,
    IPdfReportService pdfReport,
    IFileStorage fileStorage) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private string ActiveRole => User.FindFirst("active_role")?.Value ?? "";

    /// <summary>مرکز مدیریت فقط برای کادر (مدیر/معاون/مشاور/…)، نه والد/دانش‌آموز.</summary>
    private bool IsStaffView() => CalendarRules.IsStaffRole(ActiveRole);

    /// <summary>نقش معلم — معلم‌ها در این مرکز فقط جلسات خودشان را می‌بینند (TASK 05).</summary>
    private bool IsTeacherOnly() => ActiveRole == AppRoles.Teacher;

    private async Task<Guid?> MyStaffIdAsync()
    {
        var uid = UserId;
        if (uid is null) return null;
        return await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.UserId == uid && !s.IsDeleted && s.IsActive)
            .Select(s => (Guid?)s.Id).FirstOrDefaultAsync();
    }

    public sealed class MeetingRow
    {
        public Guid Id { get; set; }
        public string StudentName { get; set; } = string.Empty;
        public string ClassroomName { get; set; } = string.Empty;
        public string TeacherName { get; set; } = "—";
        public string ReasonFa { get; set; } = string.Empty;
        public ParentMeetingStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public string Badge { get; set; } = string.Empty;
        public DateTime? ScheduledStartUtc { get; set; }
        public string ScheduledStartFa { get; set; } = "—";
        public DateTime? FollowUpDueUtc { get; set; }
        public bool IsFollowUpOverdue { get; set; }
        public string ModeFa { get; set; } = string.Empty;
        public bool RequestedByStaff { get; set; }
        public string RequestedByFa { get; set; } = string.Empty;
        public string? FollowUpActionsFa { get; set; }
        public string? FollowUpOwnerName { get; set; }
        /// <summary>OR-07.2.1 TASK 02: جلسهٔ خاتمه‌یافتهٔ ناقص (بدون نتیجه/حضور) — برای نمایش در دستهٔ «جلسات ناقص»</summary>
        public bool Incomplete { get; set; }
        // OR-07.2.2 TASK 03: وضعیت یکپارچهٔ کامل بودن جلسه (از سیاست واحد ParentMeetingCompletenessRules)
        public ParentMeetingCompleteness Completeness { get; set; }
        public string CompletenessFa { get; set; } = string.Empty;
        public string CompletenessBadge { get; set; } = string.Empty;
    }

    public sealed class Stats
    {
        public int OpenCount { get; set; }
        /// <summary>درخواست‌های جدید (Requested — منتظر بررسی معلم/مدرسه)</summary>
        public int NewRequestsCount { get; set; }
        /// <summary>در انتظار پاسخ (Requested + UnderReview)</summary>
        public int AwaitingResponseCount { get; set; }
        /// <summary>در انتظار تأیید طرفین (TimeProposed + Rescheduled)</summary>
        public int AwaitingConfirmationCount { get; set; }
        /// <summary>جلسات تأییدشده (Accepted)</summary>
        public int ConfirmedCount { get; set; }
        /// <summary>جلسات امروز</summary>
        public int TodayCount { get; set; }
        /// <summary>جلسات هفتهٔ آینده</summary>
        public int NextWeekCount { get; set; }
        public int UpcomingCount { get; set; }
        public int CompletedCount { get; set; }
        /// <summary>جلسات خاتمه‌یافتهٔ ناقص (بدون نتیجه/حضور — رکوردهای ناسازگار قدیمی؛ بدون تغییر خودکار)</summary>
        public int IncompleteCount { get; set; }
        public int CancelledCount { get; set; }
        public int RejectedCount { get; set; }
        public int RejectedOrCancelledCount { get; set; }
        /// <summary>اقدامات پیگیری باز (جلسهٔ خاتمه‌یافته با اقدام پیگیری که هنوز پیگیری نشده)</summary>
        public int OpenFollowUpsCount { get; set; }
        public int FollowUpOverdueCount { get; set; }
        // OR-07.2.2 TASK 01: صف تأیید و نیازمند اصلاح اقدامات پیگیری (داده واقعی از MeetingFollowUpAction)
        public int FollowUpsAwaitingReviewCount { get; set; }
        public int FollowUpsNeedsRevisionCount { get; set; }
    }

    /// <summary>
    /// صفحهٔ مرکز مدیریت جلسات با کارت‌های آماری و فیلترها.
    /// فیلترها: سال تحصیلی، کلاس، معلم، دانش‌آموز (نام/شماره پرونده)، وضعیت، پیگیری معوق.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Index(Guid? academicYearId, Guid? classroomId, Guid? teacherStaffId,
        string? searchStudent, ParentMeetingStatus? status, bool overdueFollowUpsOnly = false,
        ParentMeetingMode? meetingMode = null)
    {
        if (!IsStaffView()) return Forbid();
        var sid = SchoolId;
        if (sid is null) return Forbid();
        var staffId = await MyStaffIdAsync();
        var teacherOnly = IsTeacherOnly();

        var q = db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.SchoolId == sid && !m.IsDeleted);

        // دامنهٔ دسترسی: معلم فقط جلسات مربوط به خودش (TASK 05)
        if (teacherOnly)
        {
            if (staffId is null) return Forbid();
            q = q.Where(m => m.TeacherStaffId == staffId);
        }

        if (status is ParentMeetingStatus st) q = q.Where(m => m.Status == st);
        if (meetingMode is ParentMeetingMode mm) q = q.Where(m => m.Mode == mm);
        if (teacherStaffId is Guid tid) q = q.Where(m => m.TeacherStaffId == tid);
        if (classroomId is Guid cid) q = q.Where(m => m.Student!.ClassroomId == cid);
        if (academicYearId is Guid yid) q = q.Where(m => m.Student!.AcademicYearId == yid);
        if (!string.IsNullOrWhiteSpace(searchStudent))
        {
            var s = searchStudent.Trim();
            q = q.Where(m => (m.Student!.FirstName + " " + m.Student.LastName).Contains(s)
                             || m.Student.FileNumber!.Contains(s));
        }

        var raw = await q
            .Include(m => m.Student).ThenInclude(s => s!.Classroom)
            .Include(m => m.TeacherStaff)
            .Include(m => m.FollowUpOwnerStaff)
            .OrderByDescending(m => m.RequestedAtUtc)
            .ToListAsync();

        var now = DateTime.UtcNow;
        // OR-07.2.3 TASK 02: اقدامات پیگیری جلسات برای تفکیک «دارای مصوبات باز» / «مصوبات تکمیل‌شده»
        var meetingIdsForActions = raw.Select(m => m.Id).ToList();
        var meetingActions = meetingIdsForActions.Count == 0
            ? new List<MeetingFollowUpAction>()
            : await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.SchoolId == sid && !a.IsDeleted && meetingIdsForActions.Contains(a.MeetingId))
                .ToListAsync();
        var actionsByMeeting = meetingActions.GroupBy(a => a.MeetingId).ToDictionary(g => g.Key, g => g.ToList());
        var rows = raw.Select(m => new MeetingRow
        {
            Id = m.Id,
            StudentName = m.Student is null ? "—" : m.Student.FirstName + " " + m.Student.LastName,
            ClassroomName = m.Student?.Classroom?.Name ?? "—",
            TeacherName = m.TeacherStaff is null ? "—" : m.TeacherStaff.FirstName + " " + m.TeacherStaff.LastName,
            ReasonFa = m.ReasonFa ?? m.ParentNote ?? "—",
            Status = m.Status,
            StatusFa = ParentMeetingRequest.ToFa(m.Status),
            Badge = ParentMeetingRequest.BadgeClass(m.Status),
            ScheduledStartUtc = m.ScheduledStartUtc,
            ScheduledStartFa = m.ScheduledStartUtc is DateTime d ? PersianDateHelper.ToJalaliDateTimeString(d) : "—",
            FollowUpDueUtc = m.FollowUpDueUtc,
            IsFollowUpOverdue = m.FollowUpDueUtc is DateTime fd && fd < now && ParentMeetingWorkflow.IsOpen(m.Status),
            ModeFa = ParentMeetingRequest.ModeFa(m.Mode),
            RequestedByStaff = m.RequestedByStaff,
            RequestedByFa = m.RequestedByStaff ? "مدرسه" : "والد",
            FollowUpActionsFa = m.FollowUpActionsFa,
            FollowUpOwnerName = m.FollowUpOwnerStaff is null ? null : m.FollowUpOwnerStaff.FirstName + " " + m.FollowUpOwnerStaff.LastName,
            Incomplete = m.IsIncomplete,
            // OR-07.2.2 TASK 03 + OR-07.2.3 TASK 02: وضعیت یکپارچهٔ زمان‌بندی/برگزاری (سیاست واحد با اقدامات پیگیری)
            Completeness = ParentMeetingCompletenessRules.Classify(m, now,
                actionsByMeeting.TryGetValue(m.Id, out var actList) ? actList : null),
            CompletenessFa = ParentMeetingCompletenessRules.ToFa(ParentMeetingCompletenessRules.Classify(m, now,
                actionsByMeeting.TryGetValue(m.Id, out var actList2) ? actList2 : null)),
            CompletenessBadge = ParentMeetingCompletenessRules.BadgeClass(ParentMeetingCompletenessRules.Classify(m, now,
                actionsByMeeting.TryGetValue(m.Id, out var actList3) ? actList3 : null)),
        }).ToList();

        if (overdueFollowUpsOnly) rows = rows.Where(r => r.IsFollowUpOverdue).ToList();

        // OR-07.2.1 TASK 02: کارت‌های آماری مطابق مأموریت
        var todayLocal = PersianDateHelper.TodayInTimeZone();
        var todayStartUtc = PersianDateHelper.JalaliToUtc(todayLocal);
        var todayEndUtc = PersianDateHelper.JalaliToUtc(todayLocal.AddDays(1));
        var weekEndUtc = PersianDateHelper.JalaliToUtc(todayLocal.AddDays(7));
        bool IsToday(MeetingRow r) => r.ScheduledStartUtc is DateTime s && s >= todayStartUtc && s < todayEndUtc;
        bool IsNextWeek(MeetingRow r) => r.ScheduledStartUtc is DateTime s && s >= todayEndUtc && s < weekEndUtc;

        var stats = new Stats
        {
            OpenCount = rows.Count(r => ParentMeetingWorkflow.IsOpen(r.Status)),
            NewRequestsCount = rows.Count(r => r.Status == ParentMeetingStatus.Requested),
            AwaitingResponseCount = rows.Count(r => r.Status is ParentMeetingStatus.Requested or ParentMeetingStatus.UnderReview),
            AwaitingConfirmationCount = rows.Count(r => r.Status is ParentMeetingStatus.TimeProposed or ParentMeetingStatus.Rescheduled),
            ConfirmedCount = rows.Count(r => r.Status == ParentMeetingStatus.Accepted),
            TodayCount = rows.Count(IsToday),
            NextWeekCount = rows.Count(IsNextWeek),
            UpcomingCount = rows.Count(r => r.Status == ParentMeetingStatus.Accepted && r.ScheduledStartUtc is DateTime up && up >= now),
            CompletedCount = rows.Count(r => r.Status == ParentMeetingStatus.Completed),
            IncompleteCount = rows.Count(r => r.Incomplete),
            CancelledCount = rows.Count(r => r.Status == ParentMeetingStatus.Cancelled),
            RejectedCount = rows.Count(r => r.Status == ParentMeetingStatus.Rejected),
            RejectedOrCancelledCount = rows.Count(r => r.Status is ParentMeetingStatus.Rejected or ParentMeetingStatus.Cancelled),
            OpenFollowUpsCount = rows.Count(r => !string.IsNullOrWhiteSpace(r.FollowUpActionsFa) && !r.IsFollowUpOverdue && ParentMeetingWorkflow.IsOpen(r.Status) == false),
            FollowUpOverdueCount = rows.Count(r => r.IsFollowUpOverdue),
            // OR-07.2.2 TASK 01: صف تأیید و نیازمند اصلاح اقدامات پیگیری (مستقیم از MeetingFollowUpAction — مستقل از فیلتر جدول)
            FollowUpsAwaitingReviewCount = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
                .CountAsync(a => a.SchoolId == sid && !a.IsDeleted && a.Status == FollowUpActionStatus.SubmittedForApproval),
            FollowUpsNeedsRevisionCount = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
                .CountAsync(a => a.SchoolId == sid && !a.IsDeleted && a.Status == FollowUpActionStatus.NeedsRevision),
        };

        ViewData["Meetings"] = rows;
        ViewData["Stats"] = stats;
        ViewData["StatusOptions"] = Enum.GetValues<ParentMeetingStatus>()
            .Select(s => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(ParentMeetingRequest.ToFa(s), s.ToString())).ToList();
        ViewData["ClassroomOptions"] = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SchoolId == sid && !c.IsDeleted)
            .OrderBy(c => c.Name).Select(c => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(c.Name, c.Id.ToString())).ToListAsync();
        ViewData["TeacherOptions"] = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && !s.IsDeleted && s.IsActive && s.Position == StaffPosition.Teacher)
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(s.FirstName + " " + s.LastName, s.Id.ToString())).ToListAsync();
        ViewData["YearOptions"] = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
            .Where(y => y.SchoolId == sid && !y.IsDeleted)
            .OrderByDescending(y => y.Id)
            .Select(y => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(y.Title, y.Id.ToString())).ToListAsync();
        ViewData["TeacherOnly"] = teacherOnly;
        ViewData["Title"] = "مرکز مدیریت جلسات اولیا و مربیان";
        return View();
    }

    /// <summary>جزئیات کامل جلسه (برای کادر — شامل یادداشت داخلی مدرسه که فقط برای کادر نمایش داده می‌شود).</summary>
    [HttpGet]
    public async Task<IActionResult> Details(Guid id)
    {
        if (!IsStaffView()) return Forbid();
        var sid = SchoolId;
        if (sid is null) return Forbid();
        var m = await db.ParentMeetingRequests.IgnoreQueryFilters().Include(x => x.Student).ThenInclude(x => x!.Classroom)
            .Include(x => x.TeacherStaff).Include(x => x.FollowUpOwnerStaff).Include(x => x.Guardian)
            .Include(x => x.Subject)
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == sid && !x.IsDeleted);
        if (m is null) return NotFound();
        if (IsTeacherOnly())
        {
            var staffId = await MyStaffIdAsync();
            if (staffId is null || m.TeacherStaffId != staffId) return Forbid();
        }
        ViewData["Meeting"] = m;
        ViewData["Title"] = "جزئیات جلسه";
        var logs = await db.AuditLogs.IgnoreQueryFilters().AsNoTracking()
            .Where(l => l.EntityType == nameof(ParentMeetingRequest) && l.EntityId == m.Id.ToString())
            .OrderBy(l => l.OccurredAt).ToListAsync();
        ViewData["Logs"] = logs;
        ViewData["FollowUpOwnerOptions"] = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && !s.IsDeleted && s.IsActive)
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(s.FirstName + " " + s.LastName, s.Id.ToString())).ToListAsync();
        // OR-07.2.1 TASK 04: اقدامات پیگیری این جلسه (چند اقدام مستقل)
        var meetingFollowUps = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
            .Include(a => a.OwnerStaff).Include(a => a.OwnerGuardian).Include(a => a.OwnerStudent)
            .Where(a => a.MeetingId == m.Id && a.SchoolId == sid && !a.IsDeleted)
            .OrderByDescending(a => a.CreatedAt).ToListAsync();
        ViewData["FollowUpActions"] = meetingFollowUps;
        // OR-07.2.3 TASK 02: وضعیت کامل‌بودن یکپارچه با در نظر گرفتن اقدامات پیگیری
        ViewData["Completeness"] = ParentMeetingCompletenessRules.Classify(m, DateTime.UtcNow, meetingFollowUps);
        return View();
    }

    /// <summary>OR-07.1 TASK 03: ثبت درخواست جلسه از سوی مدرسه (معلم یا مدیر) — RequestedByStaff=true.</summary>
    [HttpGet]
    public async Task<IActionResult> Create(Guid? studentId)
    {
        if (!IsStaffView()) return Forbid();
        var sid = SchoolId;
        ViewData["StudentOptions"] = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && !s.IsDeleted)
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(s.FirstName + " " + s.LastName + " (" + s.FileNumber + ")", s.Id.ToString())).ToListAsync();
        ViewData["TeacherOptions"] = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && !s.IsDeleted && s.IsActive && s.Position == StaffPosition.Teacher)
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(s.FirstName + " " + s.LastName, s.Id.ToString())).ToListAsync();
        ViewData["SelectedStudentId"] = studentId;
        ViewData["Title"] = "ثبت درخواست جلسه از سوی مدرسه";
        return View();
    }

    /// <summary>OR-07.1 TASK 03: ثبت درخواست جلسه از سوی مدرسه (POST).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Guid studentId, Guid teacherStaffId, string? reasonFa, string? slotsFa,
        ParentMeetingMode mode = ParentMeetingMode.InPerson)
    {
        if (!IsStaffView()) return Forbid();
        var sid = SchoolId;
        if (sid is null) return Forbid();
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == studentId && s.SchoolId == sid && !s.IsDeleted);
        if (student is null) { TempData["Error"] = "دانش‌آموز یافت نشد."; return RedirectToAction(nameof(Create)); }
        var teacher = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == teacherStaffId && s.SchoolId == sid && !s.IsDeleted && s.IsActive
                                      && s.Position == StaffPosition.Teacher);
        if (teacher is null) { TempData["Error"] = "معلم انتخاب‌شده معتبر نیست."; return RedirectToAction(nameof(Create)); }
        var guardianJoin = await db.StudentGuardians.IgnoreQueryFilters().AsNoTracking()
            .Where(g => g.StudentId == studentId).OrderBy(g => g.IsPrimary ? 0 : 1).FirstOrDefaultAsync();
        if (guardianJoin is null)
        {
            TempData["Error"] = "برای این دانش‌آموز سرپرستی ثبت نشده است؛ ابتدا سرپرست را در پروندهٔ دانش‌آموز ثبت کنید.";
            return RedirectToAction(nameof(Create));
        }
        if (!string.IsNullOrWhiteSpace(slotsFa) && FirstSlot(slotsFa) is null)
        {
            TempData["Error"] = "زمان‌های پیشنهادی نامعتبر است؛ قالب شمسی مانند 1405/10/12 14:30 وارد کنید.";
            return RedirectToAction(nameof(Create));
        }
        // OR-07.2.3 TASK 01: درخواست جلسهٔ عادی برای زمان گذشته مجاز نیست (حتی از سوی مدیر)
        var slotsPastErr = ParentMeetingTimingRules.ValidateProposedSlotsFa(slotsFa, DateTime.UtcNow);
        if (slotsPastErr is not null)
        {
            TempData["Error"] = slotsPastErr;
            return RedirectToAction(nameof(Create));
        }
        var entity = new ParentMeetingRequest
        {
            SchoolId = sid.Value,
            StudentId = studentId,
            GuardianId = guardianJoin.GuardianId,
            TeacherStaffId = teacherStaffId,
            ProposedSlotsFaCsv = string.IsNullOrWhiteSpace(slotsFa) ? null : slotsFa.Trim(),
            ReasonFa = string.IsNullOrWhiteSpace(reasonFa) ? null : reasonFa.Trim(),
            Mode = mode,
            RequestedByStaff = true,
            RequestedByUserId = UserId,
            Status = ParentMeetingStatus.Requested,
        };
        db.ParentMeetingRequests.Add(entity);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(ParentMeetingRequest), entity.Id.ToString(), AuditAction.Create,
            summaryFa: $"درخواست جلسه از سوی مدرسه برای «{student.FirstName} {student.LastName}» با معلم «{teacher.FirstName} {teacher.LastName}» ثبت شد (نوع: {ParentMeetingRequest.ModeFa(mode)}).",
            schoolId: sid);
        TempData["Success"] = "درخواست جلسه ثبت شد و برای والد ارسال می‌شود تا زمان را تأیید کند.";
        return RedirectToAction(nameof(Details), new { id = entity.Id });
    }

    /// <summary>
    /// OR-07.2.1 TASK 04: تعریف یک اقدام پیگیری جدید برای جلسه (مدیر/کادر یا معلم ذی‌ربط).
    /// عنوان، شرح، مسئول (کادر/والد/دانش‌آموز)، اولویت، مهلت شمسی.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddFollowUpAction(Guid meetingId, string titleFa, string? descriptionFa,
        FollowUpOwnerKind ownerKind = FollowUpOwnerKind.Staff, Guid? ownerStaffId = null,
        FollowUpPriority priority = FollowUpPriority.Normal, string? dueJalali = null, string? dueTime = null)
    {
        if (!IsStaffView()) return Forbid();
        var sid = SchoolId;
        if (sid is null) return Forbid();
        var meeting = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Include(m => m.Student).FirstOrDefaultAsync(m => m.Id == meetingId && m.SchoolId == sid && !m.IsDeleted);
        if (meeting is null) return NotFound();
        if (IsTeacherOnly())
        {
            var myId = await MyStaffIdAsync();
            if (myId is null || meeting.TeacherStaffId != myId) return Forbid();
        }
        if (string.IsNullOrWhiteSpace(titleFa))
        { TempData["Error"] = "عنوان اقدام پیگیری الزامی است."; return RedirectToAction(nameof(Details), new { id = meetingId }); }

        // تعیین مسئول بر اساس نوع
        Guid? ownerGuardianId = null, ownerStudentId = null;
        if (ownerKind == FollowUpOwnerKind.Parent)
        {
            var guardian = await db.StudentGuardians.IgnoreQueryFilters().AsNoTracking()
                .Where(g => g.StudentId == meeting.StudentId).OrderBy(g => g.IsPrimary ? 0 : 1)
                .Select(g => (Guid?)g.GuardianId).FirstOrDefaultAsync();
            if (guardian is null)
            { TempData["Error"] = "برای این دانش‌آموز سرپرستی ثبت نشده؛ مسئول والد ممکن نیست."; return RedirectToAction(nameof(Details), new { id = meetingId }); }
            ownerGuardianId = guardian;
            ownerStaffId = null;
        }
        else if (ownerKind == FollowUpOwnerKind.Student)
        {
            ownerStudentId = meeting.StudentId;
            ownerStaffId = null;
        }
        else
        {
            // کادر/معلم — پیش‌فرض معلم جلسه یا انتخاب مدیر
            ownerStaffId = ownerStaffId ?? meeting.TeacherStaffId;
            if (ownerStaffId is null)
            { TempData["Error"] = "برای مسئول از کادر، تعیین معلم یا کادر مسئول الزامی است."; return RedirectToAction(nameof(Details), new { id = meetingId }); }
            var st = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == ownerStaffId && s.SchoolId == sid && !s.IsDeleted && s.IsActive);
            if (st is null)
            { TempData["Error"] = "مسئول انتخاب‌شده معتبر نیست."; return RedirectToAction(nameof(Details), new { id = meetingId }); }
        }

        DateTime? dueUtc = null;
        if (!string.IsNullOrWhiteSpace(dueJalali))
        {
            if (!PersianDateHelper.TryJalaliDateTimeToUtc(dueJalali, dueTime, out var d))
            { TempData["Error"] = "مهلت انجام معتبر نیست؛ قالب شمسی مثل 1405/10/25 و ساعت 10:00."; return RedirectToAction(nameof(Details), new { id = meetingId }); }
            dueUtc = d;
        }

        var entity = new MeetingFollowUpAction
        {
            SchoolId = sid.Value, MeetingId = meetingId,
            TitleFa = titleFa.Trim(), DescriptionFa = string.IsNullOrWhiteSpace(descriptionFa) ? null : descriptionFa.Trim(),
            OwnerKind = ownerKind, OwnerStaffId = ownerStaffId, OwnerGuardianId = ownerGuardianId, OwnerStudentId = ownerStudentId,
            Priority = priority, DueAtUtc = dueUtc,
            Status = FollowUpActionStatus.Pending,
        };
        db.MeetingFollowUpActions.Add(entity);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(MeetingFollowUpAction), entity.Id.ToString(), AuditAction.Create,
            summaryFa: $"تعریف اقدام پیگیری «{entity.TitleFa}» برای جلسهٔ «{meeting.Student?.FirstName ?? "دانش‌آموز"}» — مسئول: {MeetingFollowUpAction.OwnerKindFa(ownerKind)} — اولویت: {MeetingFollowUpAction.PriorityFa(priority)}.",
            schoolId: sid);
        TempData["Success"] = "اقدام پیگیری ثبت شد.";
        return RedirectToAction(nameof(Details), new { id = meetingId });
    }

    /// <summary>
    /// OR-08.1 TASK 00-4: تبدیل کنترل‌شدهٔ «اقدام پیگیری متنی قدیمی» (FollowUpActionsFa) به یک اقدام پیگیری ساختاریافته.
    /// متن قدیمی در DescriptionFa حفظ می‌شود و دست‌نخورده می‌ماند؛ مسئول/مهلت باید توسط کاربر مجاز تعیین شود (جعل نمی‌شود).
    /// از تبدیل تکراری جلوگیری می‌شود (نشانگر در AuditLog)؛ Audit ثبت می‌شود.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConvertLegacyFollowUp(Guid meetingId, string? titleFa, string? ownerKind,
        Guid? ownerStaffId = null, FollowUpPriority priority = FollowUpPriority.Normal,
        string? dueJalali = null, string? dueTime = null)
    {
        if (!IsStaffView()) return Forbid();
        var sid = SchoolId;
        if (sid is null) return Forbid();
        var meeting = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Include(m => m.Student).FirstOrDefaultAsync(m => m.Id == meetingId && m.SchoolId == sid && !m.IsDeleted);
        if (meeting is null) return NotFound();
        if (IsTeacherOnly())
        {
            var myId = await MyStaffIdAsync();
            if (myId is null || meeting.TeacherStaffId != myId) return Forbid();
        }
        if (string.IsNullOrWhiteSpace(meeting.FollowUpActionsFa))
        {
            TempData["Error"] = "برای این جلسه متن اقدام پیگیری قدیمی ثبت نشده است؛ نیازی به تبدیل نیست.";
            return RedirectToAction(nameof(Details), new { id = meetingId });
        }
        // جلوگیری از تبدیل تکراری: آیا قبلاً از این جلسه legacy تبدیل شده است؟ (نشانگر در AuditLog)
        var marker = $"legacy-convert:{meetingId}";
        var already = await db.AuditLogs.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(l => l.EntityType == nameof(MeetingFollowUpAction) && l.SummaryFa != null && l.SummaryFa.Contains(marker));
        if (already)
        {
            TempData["Error"] = "اقدام پیگیری متنی این جلسه قبلاً به مصوبهٔ ساختاریافته تبدیل شده است؛ تبدیل تکراری مجاز نیست (متن قدیمی حفظ شده است).";
            return RedirectToAction(nameof(Details), new { id = meetingId });
        }
        var kind = Enum.TryParse<FollowUpOwnerKind>(ownerKind, out var ok) ? ok : FollowUpOwnerKind.Staff;
        Guid? ownerGuardianId = null, ownerStudentId = null;
        if (kind == FollowUpOwnerKind.Parent)
        {
            ownerGuardianId = await db.StudentGuardians.IgnoreQueryFilters().AsNoTracking()
                .Where(g => g.StudentId == meeting.StudentId).OrderBy(g => g.IsPrimary ? 0 : 1)
                .Select(g => (Guid?)g.GuardianId).FirstOrDefaultAsync();
            if (ownerGuardianId is null)
            { TempData["Error"] = "برای این دانش‌آموز سرپرستی ثبت نشده؛ مسئول والد ممکن نیست."; return RedirectToAction(nameof(Details), new { id = meetingId }); }
            ownerStaffId = null;
        }
        else if (kind == FollowUpOwnerKind.Student)
        {
            ownerStudentId = meeting.StudentId; ownerStaffId = null;
        }
        else
        {
            ownerStaffId ??= meeting.TeacherStaffId;
            if (ownerStaffId is null)
            { TempData["Error"] = "برای مسئول از کادر، تعیین معلم یا کادر مسئول الزامی است."; return RedirectToAction(nameof(Details), new { id = meetingId }); }
            var st = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == ownerStaffId && s.SchoolId == sid && !s.IsDeleted && s.IsActive);
            if (st is null)
            { TempData["Error"] = "مسئول انتخاب‌شده معتبر نیست."; return RedirectToAction(nameof(Details), new { id = meetingId }); }
        }
        DateTime? dueUtc = null;
        if (!string.IsNullOrWhiteSpace(dueJalali))
        {
            if (!PersianDateHelper.TryJalaliDateTimeToUtc(dueJalali, dueTime, out var d))
            { TempData["Error"] = "مهلت انجام معتبر نیست؛ قالب شمسی مثل 1405/10/25 و ساعت 10:00."; return RedirectToAction(nameof(Details), new { id = meetingId }); }
            dueUtc = d;
        }
        var legacyText = meeting.FollowUpActionsFa.Trim();
        var title = !string.IsNullOrWhiteSpace(titleFa) ? titleFa.Trim()
            : (legacyText.Length > 80 ? legacyText[..80] + "…" : legacyText);
        var entity = new MeetingFollowUpAction
        {
            SchoolId = sid.Value, MeetingId = meetingId,
            TitleFa = title, DescriptionFa = "منبع: متن قدیمی اقدام پیگیری جلسه — " + legacyText,
            OwnerKind = kind, OwnerStaffId = ownerStaffId, OwnerGuardianId = ownerGuardianId, OwnerStudentId = ownerStudentId,
            Priority = priority, DueAtUtc = dueUtc,
            Status = FollowUpActionStatus.Pending,
        };
        db.MeetingFollowUpActions.Add(entity);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(MeetingFollowUpAction), entity.Id.ToString(), AuditAction.Create,
            summaryFa: $"تبدیل مصوبهٔ متنی قدیمی به اقدام پیگیری ساختاریافته «{entity.TitleFa}» برای جلسهٔ «{meeting.Student?.FirstName ?? "دانش‌آموز"}» — {marker} — مسئول: {MeetingFollowUpAction.OwnerKindFa(kind)}؛ متن قدیمی حفظ شد.",
            schoolId: sid);
        TempData["Success"] = "متن اقدام پیگیری قدیمی به مصوبهٔ ساختاریافته تبدیل شد (متن قدیمی حفظ شده است).";
        return RedirectToAction(nameof(Details), new { id = meetingId });
    }

    // ===================== OR-07.2.3 TASK 01: «ثبت جلسهٔ برگزارشدهٔ گذشته» (فرآیند مستقل با دلیل و Audit) =====================

    /// <summary>
    /// OR-07.2.3 TASK 01: فرم «ثبت جلسهٔ برگزارشدهٔ گذشته» برای جلساتی که واقعاً برگزار شده‌اند اما زمان‌بندی آن‌ها
    /// انجام نشده بود (چون درخواست عادی برای گذشته رد می‌شود و این راه میان‌بر ثبت صورت‌جلسه نیست).
    /// فقط کادر مجاز؛ نیازمند دلیل، زمان واقعی، شرکت‌کنندگان و صورت‌جلسه — همراه با ثبت هویت ثبت‌کننده و Audit.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> RecordHeld()
    {
        if (!IsStaffView()) return Forbid();
        var sid = SchoolId;
        ViewData["StudentOptions"] = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && !s.IsDeleted)
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(s.FirstName + " " + s.LastName + " (" + s.FileNumber + ")", s.Id.ToString())).ToListAsync();
        ViewData["TeacherOptions"] = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && !s.IsDeleted && s.IsActive && s.Position == StaffPosition.Teacher)
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(s.FirstName + " " + s.LastName, s.Id.ToString())).ToListAsync();
        ViewData["Title"] = "ثبت جلسهٔ برگزارشده (گذشته)";
        return View();
    }

    /// <summary>
    /// OR-07.2.3 TASK 01: ثبت واقعی جلسهٔ برگزارشدهٔ گذشته با دلیل تأخیر، زمان واقعی، شرکت‌کنندگان و صورت‌جلسه.
    /// اعتبارسنجی سمت سرور با زیرساخت مشترک شمسی/UTC — زمان واقعی باید واقعاً در گذشته باشد.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordHeld(Guid studentId, Guid teacherStaffId, string? reasonFa, string? delayReasonFa,
        string? actualStartJalali, string? actualStartTime, string? actualEndJalali, string? actualEndTime,
        ParentMeetingMode mode = ParentMeetingMode.InPerson,
        ParentMeetingAttendance teacherAttendance = ParentMeetingAttendance.NotRecorded,
        ParentMeetingAttendance parentAttendance = ParentMeetingAttendance.NotRecorded,
        ParentMeetingAttendance studentAttendance = ParentMeetingAttendance.NotRecorded,
        string? outcomeFa = null, string? minutesTopicsFa = null, string? minutesDecisionsFa = null,
        string? minutesAgreementsFa = null, string? minutesProblemsFa = null, string? minutesTeacherProposalsFa = null,
        string? sharedSummaryFa = null, string? internalNoteFa = null,
        string? titleFa = null, ParentMeetingAttendance overallAttendance = ParentMeetingAttendance.Present)
    {
        if (!IsStaffView()) return Forbid();
        var sid = SchoolId;
        if (sid is null) return Forbid();
        if (string.IsNullOrWhiteSpace(delayReasonFa))
        {
            TempData["Error"] = "دلیل ثبت با تأخیر جلسه الزامی است.";
            return RedirectToAction(nameof(RecordHeld));
        }
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == studentId && s.SchoolId == sid && !s.IsDeleted);
        if (student is null) { TempData["Error"] = "دانش‌آموز یافت نشد."; return RedirectToAction(nameof(RecordHeld)); }
        var teacher = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == teacherStaffId && s.SchoolId == sid && !s.IsDeleted && s.IsActive
                                      && s.Position == StaffPosition.Teacher);
        if (teacher is null) { TempData["Error"] = "معلم انتخاب‌شده معتبر نیست."; return RedirectToAction(nameof(RecordHeld)); }
        var guardianJoin = await db.StudentGuardians.IgnoreQueryFilters().AsNoTracking()
            .Where(g => g.StudentId == studentId).OrderBy(g => g.IsPrimary ? 0 : 1).FirstOrDefaultAsync();
        if (guardianJoin is null)
        {
            TempData["Error"] = "برای این دانش‌آموز سرپرستی ثبت نشده است.";
            return RedirectToAction(nameof(RecordHeld));
        }
        if (!PersianDateHelper.TryJalaliDateTimeToUtc(actualStartJalali, actualStartTime, out var actualStartUtc)
            || !PersianDateHelper.TryJalaliDateTimeToUtc(actualEndJalali, actualEndTime, out var actualEndUtc))
        {
            TempData["Error"] = "زمان واقعی شروع/پایان معتبر نیست؛ قالب شمسی مانند 1405/10/02 17:00 وارد کنید.";
            return RedirectToAction(nameof(RecordHeld));
        }
        var now = DateTime.UtcNow;
        if (actualStartUtc >= now)
        {
            TempData["Error"] = "برای ثبت «جلسهٔ برگزارشدهٔ گذشته» زمان واقعی شروع باید در گذشته باشد؛ برای جلسهٔ آینده از درخواست عادی استفاده کنید.";
            return RedirectToAction(nameof(RecordHeld));
        }
        if (actualEndUtc <= actualStartUtc)
        {
            TempData["Error"] = "زمان پایان باید بعد از زمان شروع باشد.";
            return RedirectToAction(nameof(RecordHeld));
        }
        if (string.IsNullOrWhiteSpace(outcomeFa) && string.IsNullOrWhiteSpace(minutesTopicsFa)
            && string.IsNullOrWhiteSpace(minutesDecisionsFa) && string.IsNullOrWhiteSpace(minutesAgreementsFa))
        {
            TempData["Error"] = "ثبت حداقل یکی از موارد صورت‌جلسه (نتیجه/موضوعات/مصوبات/توافقات) الزامی است.";
            return RedirectToAction(nameof(RecordHeld));
        }
        // OR-07.2.3 TASK 01: ادامه در قطعهٔ بعد
        return await RecordHeldCoreAsync(sid.Value, student, teacher.Id, guardianJoin.GuardianId, reasonFa, delayReasonFa, titleFa,
            mode, actualStartUtc, actualEndUtc, overallAttendance, teacherAttendance, parentAttendance, studentAttendance,
            outcomeFa, minutesTopicsFa, minutesDecisionsFa, minutesAgreementsFa, minutesProblemsFa, minutesTeacherProposalsFa,
            sharedSummaryFa, internalNoteFa, now);
    }

    /// <summary>OR-07.2.3 TASK 01: پیاده‌سازی ذخیره~سازی ثبت جلسهٔ برگزارشدهٔ گذشته (ذخیره، تقویم، Audit).</summary>
    private async Task<IActionResult> RecordHeldCoreAsync(Guid sid, SchoolYar.Domain.Entities.Student student,
        Guid teacherId, Guid guardianId, string? reasonFa, string? delayReasonFa, string? titleFa,
        ParentMeetingMode mode, DateTime actualStartUtc, DateTime actualEndUtc,
        ParentMeetingAttendance overallAttendance, ParentMeetingAttendance teacherAttendance,
        ParentMeetingAttendance parentAttendance, ParentMeetingAttendance studentAttendance,
        string? outcomeFa, string? minutesTopicsFa, string? minutesDecisionsFa, string? minutesAgreementsFa,
        string? minutesProblemsFa, string? minutesTeacherProposalsFa, string? sharedSummaryFa, string? internalNoteFa,
        DateTime now)
    {
        var entity = new ParentMeetingRequest
        {
            SchoolId = sid,
            StudentId = student.Id,
            GuardianId = guardianId,
            TeacherStaffId = teacherId,
            ReasonFa = string.IsNullOrWhiteSpace(reasonFa) ? null : reasonFa.Trim(),
            TitleFa = string.IsNullOrWhiteSpace(titleFa) ? null : titleFa.Trim(),
            Mode = mode,
            RequestedByStaff = true,
            RequestedByUserId = UserId,
            RequestedAtUtc = now,
            Status = ParentMeetingStatus.Completed,
            CompletedAtUtc = now,
            ScheduledStartUtc = actualStartUtc,
            ScheduledEndUtc = actualEndUtc,
            ActualStartUtc = actualStartUtc,
            ActualEndUtc = actualEndUtc,
            Attendance = overallAttendance,
            TeacherAttendance = teacherAttendance,
            ParentAttendance = parentAttendance,
            StudentAttendance = studentAttendance,
            OutcomeFa = string.IsNullOrWhiteSpace(outcomeFa) ? null : outcomeFa.Trim(),
            MinutesTopicsFa = string.IsNullOrWhiteSpace(minutesTopicsFa) ? null : minutesTopicsFa.Trim(),
            MinutesDecisionsFa = string.IsNullOrWhiteSpace(minutesDecisionsFa) ? null : minutesDecisionsFa.Trim(),
            MinutesAgreementsFa = string.IsNullOrWhiteSpace(minutesAgreementsFa) ? null : minutesAgreementsFa.Trim(),
            MinutesIssuesFa = string.IsNullOrWhiteSpace(minutesProblemsFa) ? null : minutesProblemsFa.Trim(),
            MinutesSuggestionsFa = string.IsNullOrWhiteSpace(minutesTeacherProposalsFa) ? null : minutesTeacherProposalsFa.Trim(),
            SharedSummaryFa = string.IsNullOrWhiteSpace(sharedSummaryFa) ? null : sharedSummaryFa.Trim(),
            InternalNoteFa = string.IsNullOrWhiteSpace(internalNoteFa) ? null : internalNoteFa.Trim(),
            ResponseNote = $"ثبت جلسهٔ برگزارشدهٔ گذشته — دلیل ثبت با تأخیر: {delayReasonFa!.Trim()}",
            RespondedByUserId = UserId,
            RespondedAtUtc = now,
        };
        db.ParentMeetingRequests.Add(entity);
        await db.SaveChangesAsync();
        await calendarSync.SyncParentMeetingAsync(entity.SchoolId, entity.Id,
            $"جلسه والد–معلم: {student.FirstName} {student.LastName}",
            entity.TeacherStaffId, entity.StudentId, entity.ActualStartUtc, entity.ActualEndUtc, active: true,
            studentInvited: entity.StudentAttendance == ParentMeetingAttendance.Present);
        await auditService.LogAsync(nameof(ParentMeetingRequest), entity.Id.ToString(), AuditAction.Create,
            summaryFa: $"ثبت جلسهٔ برگزارشدهٔ گذشته برای «{student.FirstName} {student.LastName}» — " +
                       $"زمان واقعی: {PersianDateHelper.ToJalaliDateTimeString(actualStartUtc)} تا {PersianDateHelper.ToJalaliDateTimeString(actualEndUtc)} — " +
                       $"ثبت‌کننده: {User.Identity?.Name ?? "—"} — دلیل ثبت با تأخیر: {delayReasonFa.Trim()}",
            schoolId: sid);
        TempData["Success"] = "جلسهٔ برگزارشدهٔ گذشته ثبت شد و در پرونده و مرکز جلسات قابل مشاهده است.";
        return RedirectToAction(nameof(Details), new { id = entity.Id });
    }

    // ===================== OR-07.2.3 TASK 04: خروجی PDF/Picture صورت‌جلسه (عمومی/داخلی) =====================

    /// <summary>OR-07.2.3 TASK 04: سربرگ مدرسه برای PDF (لوگو از فایل‌استوریج).</summary>
    private async Task<ReportSchoolHeader> BuildSchoolHeaderAsync()
    {
        var school = await db.Schools.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.SchoolId == SchoolId);
        byte[]? logo = null;
        if (!string.IsNullOrWhiteSpace(school?.LogoPath))
        {
            try
            {
                var s = await fileStorage.OpenReadAsync(school.LogoPath);
                if (s is not null) { using (s) { var ms = new MemoryStream(); await s.CopyToAsync(ms); logo = ms.ToArray(); } }
            }
            catch { /* لوگوی قدیمی/نامعتبر */ }
        }
        return new ReportSchoolHeader(
            school?.DisplayName ?? school?.Name ?? "مدرسه‌یار",
            school?.SchoolCode ?? school?.ShortName,
            school?.Address, school?.Phone, school?.Email, school?.Website, logo);
    }

    /// <summary>
    /// OR-07.2.3 TASK 04: دانلود PDF صورت‌جلسه. کنترل دسترسی در خود تولید سند:
    /// کادر مجاز (IsStaffView)؛ معلم فقط جلسات خودش (`TeacherStaffId`). `internalVersion=true` شامل یادداشت محرمانه است.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> MinutesPdf(Guid id, bool internalVersion = true)
    {
        if (!IsStaffView()) return Forbid();
        var sid = SchoolId;
        if (sid is null) return Forbid();
        var m = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Include(x => x.Student).ThenInclude(s => s!.Classroom)
            .Include(x => x.TeacherStaff)
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == sid && !x.IsDeleted);
        if (m is null) return NotFound();
        if (IsTeacherOnly())
        {
            var staffId = await MyStaffIdAsync();
            if (staffId is null || m.TeacherStaffId != staffId) return Forbid();
        }
        var actions = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.MeetingId == m.Id && a.SchoolId == sid && !a.IsDeleted)
            .OrderByDescending(a => a.CreatedAt).ToListAsync();
        var header = await BuildSchoolHeaderAsync();
        var input = SchoolYar.Web.Services.MeetingMinutesReportBuilder.Build(header, m, actions, internalVersion,
            User.Identity?.Name ?? "—");
        var bytes = pdfReport.Generate(input);
        var fileName = internalVersion ? $"meeting-minutes-internal-{m.Id:N}.pdf" : $"meeting-minutes-public-{m.Id:N}.pdf";
        return File(bytes, "application/pdf", fileName);
    }

    /// <summary>OR-07.2.3 TASK 01: تک‌منبع مشترک — از PersianDateHelper.FirstSlotUtc (همان منطق یکسان در والد/معلم/مدیر).</summary>
    private static DateTime? FirstSlot(string? csv) => PersianDateHelper.FirstSlotUtc(csv);
}
