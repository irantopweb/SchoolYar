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
    ICalendarSyncService calendarSync) : Controller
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
            // OR-07.2.2 TASK 03: وضعیت یکپارچهٔ کامل بودن (سیاست واحد)
            Completeness = ParentMeetingCompletenessRules.Classify(m, now),
            CompletenessFa = ParentMeetingCompletenessRules.ToFa(ParentMeetingCompletenessRules.Classify(m, now)),
            CompletenessBadge = ParentMeetingCompletenessRules.BadgeClass(ParentMeetingCompletenessRules.Classify(m, now)),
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
        ViewData["FollowUpActions"] = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
            .Include(a => a.OwnerStaff).Include(a => a.OwnerGuardian).Include(a => a.OwnerStudent)
            .Where(a => a.MeetingId == m.Id && a.SchoolId == sid && !a.IsDeleted)
            .OrderByDescending(a => a.CreatedAt).ToListAsync();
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

    /// <summary>OR-07.1: اولین زمان پیشنهادی معتبر شمسی → UTC (زیرساخت مشترک تاریخ).</summary>
    private static DateTime? FirstSlot(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv)) return null;
        foreach (var raw in csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var line = raw.Trim();
            var semi = line.IndexOf(';');
            var part = semi >= 0 ? line[..semi].Trim() : line;
            if (string.IsNullOrWhiteSpace(part)) continue;
            var tokens = part.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var datePart = tokens.Length > 0 ? tokens[0] : null;
            var timePart = tokens.Length > 1 ? tokens[1] : null;
            if (PersianDateHelper.TryJalaliDateTimeToUtc(datePart, timePart, out var utc)) return utc;
        }
        return null;
    }
}
