using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;

namespace SchoolYar.Web.Controllers;

/// <summary>
/// کلاس مجازی (Phase 3.7) — چرخهٔ کنترل‌شدهٔ ورود: ورود دانش‌آموزان فقط پس از
/// تأیید حضور واقعی معلم فعال است. همهٔ کنترل‌ها سمت سرور؛ Provider از طریق
/// IVirtualClassProvider (BigBlueButton یا Mock توسعه) انتخاب می‌شود.
/// </summary>
[Authorize]
public class VirtualClassController(
    SchoolYarDbContext db,
    IVirtualClassProviderFactory providers,
    ISecretProtector secrets,
    INotificationDispatcher notifications,
    ICalendarSyncService calendarSync) : Controller
{
    private Guid? SchoolId => Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;
    private Guid? UserId => Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;
    private string ActiveRole => User.FindFirst("active_role")?.Value ?? "";

    private async Task<StaffMember?> MyStaffAsync()
    {
        var uid = UserId;
        if (uid is null) return null;
        return await db.StaffMembers.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.UserId == uid && s.SchoolId == SchoolId && s.IsActive && !s.IsDeleted);
    }

    private async Task<Student?> MyStudentAsync()
    {
        var uid = UserId;
        if (uid is null) return null;
        return await db.Students.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.UserId == uid && !s.IsDeleted);
    }

    private async Task<bool> IsStaffManagerAsync()
    {
        var uid = UserId;
        if (uid is null) return false;
        var roles = await db.UserSchoolRoles.IgnoreQueryFilters().Where(r => r.UserId == uid).Select(r => r.Role).ToListAsync();
        return roles.Contains(AppRoles.SchoolAdmin) || roles.Contains(AppRoles.Principal)
            || roles.Contains(AppRoles.DeputyEducation) || roles.Contains(AppRoles.Teacher);
    }

    /// <summary>فهرست جلسات (نقش‌محور): معلم جلسات خود، دانش‌آموز کلاس خود، مدیر همه.</summary>
    [HttpGet]
    public async Task<IActionResult> Sessions()
    {
        // مدیریت جلسات رهاشده: جلسهٔ Live که از بازهٔ زمانی‌اش عبور کرده → پایان خودکار
        // (پوشش هر دو حالت: پایان برنامه‌دار گذشته، یا جلسهٔ بدون پایان که بیش از ۳ ساعت از شروعش گذشته)
        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time"));
        var threeHoursAgo = nowLocal.AddHours(-3);
        var abandoned = await db.VirtualClassSessions.IgnoreQueryFilters()
            .Where(s => s.Status == VirtualSessionStatus.Live && s.EndedAtUtc == null
                        && (s.ScheduledEndUtc < nowLocal.AddHours(-1)
                            || (s.ScheduledEndUtc == null && s.ScheduledStartUtc < threeHoursAgo)))
            .ToListAsync();
        foreach (var s in abandoned)
        {
            s.Status = VirtualSessionStatus.Ended;
            s.EndedAtUtc = DateTime.UtcNow;
        }
        if (abandoned.Count > 0) await db.SaveChangesAsync();

        var query = db.VirtualClassSessions.IgnoreQueryFilters().Include(s => s.Classroom).AsNoTracking();
        var role = ActiveRole;
        if (role == AppRoles.Student)
        {
            var student = await MyStudentAsync();
            if (student?.ClassroomId is Guid cid) query = query.Where(s => s.ClassroomId == cid);
            else query = query.Where(s => false);
        }
        else if (role == AppRoles.Parent)
        {
            query = query.Where(s => false);
        }
        else if (!await IsStaffManagerAsync())
        {
            var staff = await MyStaffAsync();
            if (staff is not null) query = query.Where(s => s.TeacherStaffId == staff.Id);
            else query = query.Where(s => false);
        }
        var rows = await query.OrderByDescending(s => s.ScheduledStartUtc).Take(50)
            .Select(s => new SessionRow
            {
                Id = s.Id, Title = s.Title ?? s.Classroom!.Name,
                ClassName = s.Classroom!.Name, SubjectName = s.Subject!.Name,
                TeacherName = s.TeacherStaff == null ? null : s.TeacherStaff.FirstName + " " + s.TeacherStaff.LastName,
                ScheduledStartUtc = s.ScheduledStartUtc, Status = s.Status,
                StatusFa = VirtualClassServer.ToFa(s.Status), Badge = VirtualClassServer.BadgeClass(s.Status),
                ProviderFa = VirtualClassServer.ToFa(s.ProviderKind),
                TeacherJoined = s.TeacherJoinedAtUtc != null,
                ScheduledEndUtc = s.ScheduledEndUtc,
                ParticipantCount = db.VirtualClassAttendances.IgnoreQueryFilters().Count(a => a.SessionId == s.Id),
            }).ToListAsync();
        ViewData["CanManage"] = await IsStaffManagerAsync();
        return View(rows);
    }

    public sealed class SessionRow
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string ClassName { get; set; } = string.Empty;
        public string? SubjectName { get; set; }
        public string? TeacherName { get; set; }
        public DateTime ScheduledStartUtc { get; set; }
        public DateTime? ScheduledEndUtc { get; set; }
        public int ParticipantCount { get; set; }
        public VirtualSessionStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public string Badge { get; set; } = string.Empty;
        public string ProviderFa { get; set; } = string.Empty;
        public bool TeacherJoined { get; set; }

        // نمایش شمسی/مدت/شرکت‌کنندگان (بازخورد Phase 3.1)
        public string StartJalali => SchoolYar.Domain.Services.PersianDateHelper.ToJalaliString(ScheduledStartUtc) + " " + ScheduledStartUtc.ToString("HH:mm");
        public string? EndJalali => ScheduledEndUtc is DateTime e
            ? SchoolYar.Domain.Services.PersianDateHelper.ToJalaliString(e) + " " + e.ToString("HH:mm") : null;
        public string DurationFa => ScheduledEndUtc is DateTime e
            ? $"{Math.Max(1, (int)(e - ScheduledStartUtc).TotalMinutes)} دقیقه" : "—";
    }
    // ===================== ایجاد جلسه =====================

    public sealed class SessionForm
    {
        public Guid ClassroomId { get; set; }
        public Guid? SubjectId { get; set; }
        public Guid? TeacherStaffId { get; set; }
        public string? Title { get; set; }
        public DateTime StartLocal { get; set; }
        public DateTime? EndLocal { get; set; }
        public Guid? ServerId { get; set; }
    }

    [HttpGet]
    [HasPermission(Permissions.VirtualClassManage)]
    public async Task<IActionResult> CreateSession()
    {
        await FillSessionBagsAsync();
        return View(new SessionForm());
    }

    private async Task FillSessionBagsAsync()
    {
        ViewData["Classrooms"] = await db.Classrooms.IgnoreQueryFilters().Where(c => c.SchoolId == SchoolId && c.IsActive && !c.IsDeleted)
            .Select(c => new { c.Id, c.Name }).ToListAsync();
        ViewData["Subjects"] = await db.Subjects.IgnoreQueryFilters().Where(s => s.SchoolId == SchoolId && s.IsActive && !s.IsDeleted)
            .Select(s => new { s.Id, s.Name }).ToListAsync();
        ViewData["Teachers"] = await db.StaffMembers.IgnoreQueryFilters().Where(s => s.SchoolId == SchoolId && s.IsActive && !s.IsDeleted)
            .Select(s => new { s.Id, Name = s.FirstName + " " + s.LastName }).ToListAsync();
        ViewData["Servers"] = await db.VirtualClassServers.IgnoreQueryFilters()
            .Where(v => v.SchoolId == SchoolId && v.IsActive && !v.IsDeleted)
            .Select(v => new { v.Id, v.Title, ProviderFa = VirtualClassServer.ToFa(v.ProviderKind) }).ToListAsync();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(Permissions.VirtualClassManage)]
    public async Task<IActionResult> CreateSession(SessionForm form)
    {
        if (form.ClassroomId == Guid.Empty) { TempData["Error"] = "کلاس الزامی است."; return RedirectToAction(nameof(Sessions)); }
        // الزام معلم معتبر + درس/عنوان مشخص (بازخورد ارزیاب Phase 3.1)
        if (form.TeacherStaffId is null || form.TeacherStaffId == Guid.Empty)
        {
            TempData["Error"] = "تعیین معلم (مسئول جلسه) الزامی است.";
            await FillSessionBagsAsync();
            return View(nameof(CreateSession), form);
        }
        if ((form.SubjectId is null || form.SubjectId == Guid.Empty) && string.IsNullOrWhiteSpace(form.Title))
        {
            TempData["Error"] = "درس یا عنوان آموزشی مشخص برای جلسه الزامی است.";
            await FillSessionBagsAsync();
            return View(nameof(CreateSession), form);
        }
        // کنترل تداخل: جلسهٔ هم‌پوشان فعال برای همین کلاس مجاز نیست
        var newStart = form.StartLocal;
        var newEnd = form.EndLocal ?? form.StartLocal.AddHours(2);
        var activeStatuses = new[] { VirtualSessionStatus.Scheduled, VirtualSessionStatus.WaitingForTeacher, VirtualSessionStatus.Live };
        var hasConflict = await db.VirtualClassSessions.IgnoreQueryFilters().AnyAsync(s =>
            s.ClassroomId == form.ClassroomId && !s.IsDeleted && activeStatuses.Contains(s.Status)
            && s.ScheduledStartUtc < newEnd
            && newStart < (s.ScheduledEndUtc ?? s.ScheduledStartUtc.AddHours(2)));
        if (hasConflict)
        {
            TempData["Error"] = "برای این کلاس جلسهٔ هم‌پوشان فعال (زمان‌بندی‌شده/در انتظار/جریان) وجود دارد — زمان دیگری انتخاب کنید.";
            await FillSessionBagsAsync();
            return View(nameof(CreateSession), form);
        }
        var server = form.ServerId is Guid sid
            ? await db.VirtualClassServers.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.Id == sid && v.SchoolId == SchoolId && !v.IsDeleted)
            : await db.VirtualClassServers.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.SchoolId == SchoolId && v.IsActive && !v.IsDeleted);
        var session = new VirtualClassSession
        {
            SchoolId = SchoolId!.Value,
            ServerId = server?.Id,
            ClassroomId = form.ClassroomId,
            SubjectId = form.SubjectId,
            TeacherStaffId = form.TeacherStaffId,
            Title = form.Title,
            ScheduledStartUtc = DateTime.SpecifyKind(form.StartLocal, DateTimeKind.Unspecified),
            ScheduledEndUtc = form.EndLocal is DateTime e ? DateTime.SpecifyKind(e, DateTimeKind.Unspecified) : null,
            Status = VirtualSessionStatus.Scheduled,
            ProviderKind = server?.ProviderKind ?? VirtualProviderKind.Mock,
            CreatedByUserId = UserId,
        };
        db.VirtualClassSessions.Add(session);
        await db.SaveChangesAsync();
        await calendarSync.SyncVirtualSessionAsync(session.SchoolId, session.Id,
            session.Title ?? session.Classroom!.Name, ToUtc(session.ScheduledStartUtc),
            session.ScheduledEndUtc is DateTime se ? ToUtc(se) : null, true, "Student,Teacher");
        TempData["Success"] = "جلسه ثبت شد. معلم با «شروع کلاس» جلسه را ایجاد و وارد می‌شود.";
        return RedirectToAction(nameof(Sessions));
    }

    private static DateTime ToUtc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified),
            TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time"));

    private static DateTime FromUtc(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(utc.Kind == DateTimeKind.Utc ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc),
            TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time"));
    // ===================== چرخهٔ ورود کنترل‌شده =====================

    /// <summary>معلم کلاس را شروع می‌کند: جلسه در Provider ایجاد می‌شود (idempotent)
    /// و وضعیت به «در انتظار ورود معلم» می‌رود. صرف ایجاد Meeting به معنای ورود معلم نیست.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> StartSession(Guid id)
    {
        var session = await LoadSessionAsync(id);
        if (session is null) return NotFound();
        if (!await CanManageSessionAsync(session)) return Forbid();

        // idempotency: کلیک تکراری جلسهٔ تکراری ایجاد نمی‌کند
        if (string.IsNullOrEmpty(session.ProviderMeetingId))
        {
            try { await StartSessionCoreAsync(session); }
            catch (Exception ex)
            {
                session.Status = VirtualSessionStatus.Failed;
                session.FailureReason = ex.Message;
                await db.SaveChangesAsync();
                TempData["Error"] = "ایجاد جلسه در سرویس مجازی ناموفق بود: " + ex.Message;
                return RedirectToAction(nameof(Sessions));
            }
            session.Status = VirtualSessionStatus.WaitingForTeacher;
            await db.SaveChangesAsync();
        }
        else if (session.Status == VirtualSessionStatus.Scheduled)
        {
            session.Status = VirtualSessionStatus.WaitingForTeacher;
            await db.SaveChangesAsync();
        }
        TempData["Success"] = "جلسه ایجاد شد. اکنون با «ورود معلم» حضور خود را تأیید کنید.";
        return RedirectToAction(nameof(Sessions));
    }

    /// <summary>تأیید حضور واقعی معلم: وضعیت «جریان زنده» + فعال‌سازی ورود دانش‌آموزان + اعلان.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TeacherJoin(Guid id)
    {
        var session = await LoadSessionAsync(id);
        if (session is null) return NotFound();
        var staff = await MyStaffAsync();
        if (staff is null || (session.TeacherStaffId is Guid tid && tid != staff.Id && !await IsStaffManagerAsync()))
            return Forbid();

        if (session.Status == VirtualSessionStatus.Scheduled)
            await StartSessionCoreAsync(session); // ورود مستقیم معلم بدون Start قبلی

        session.TeacherJoinedAtUtc = DateTime.UtcNow;
        session.StudentAccessOpenedAtUtc = DateTime.UtcNow;
        session.Status = VirtualSessionStatus.Live;
        await db.SaveChangesAsync();

        var students = await db.Students.IgnoreQueryFilters()
            .Where(s => s.ClassroomId == session.ClassroomId && s.UserId != null && s.Status == StudentStatus.Active && !s.IsDeleted)
            .Select(s => s.UserId!.Value).ToListAsync();
        await notifications.NotifyAsync(session.SchoolId, students, new NotificationMessage(
            MessageType.VirtualClassStarted, "کلاس مجازی شروع شد",
            $"کلاس مجازی «{session.Title ?? session.Classroom!.Name}» شروع شد. اکنون می‌توانید وارد شوید.",
            $"/VirtualClass/Join/{session.Id}", $"vc-start-{session.Id}"));
        await RecordAttendanceAsync(session.Id, UserId!.Value, VirtualAttendanceRole.Teacher);

        TempData["Success"] = "ورود معلم تأیید شد — دانش‌آموزان می‌توانند وارد شوند.";
        return RedirectToAction(nameof(Join), new { id });
    }

    private async Task StartSessionCoreAsync(VirtualClassSession session)
    {
        if (!string.IsNullOrEmpty(session.ProviderMeetingId)) return;
        var server = session.ServerId is Guid sid
            ? await db.VirtualClassServers.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.Id == sid && !v.IsDeleted)
            : null;
        var provider = providers.GetProvider(session.ProviderKind);
        var school = await db.Schools.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.SchoolId == session.SchoolId);
        var info = await provider.CreateMeetingAsync(new VirtualMeetingRequest(
            session.Id, school?.DisplayName ?? "مدرسه‌یار", session.Classroom!.Name,
            session.Subject?.Name, session.Title, ToUtc(session.ScheduledStartUtc),
            session.ScheduledEndUtc is DateTime se ? ToUtc(se) : null,
            server?.RecordingsEnabled ?? false, server?.Capacity, null));
        session.ProviderMeetingId = info.MeetingId;
        session.ModeratorUrl = info.ModeratorUrl;
    }
    /// <summary>
    /// ورود (معلم یا دانش‌آموز). تمام کنترل‌های دسترسی سمت سرور:
    /// معلم → لینک Moderator؛ دانش‌آموز → فقط وقتی جلسه Live است و در کلاس عضو است؛
    /// در غیر اینصورت صفحهٔ «در انتظار ورود معلم». کلیک تکراری جلسهٔ تکراری نمی‌سازد.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Join(Guid id)
    {
        var session = await LoadSessionAsync(id);
        if (session is null) return NotFound();
        var role = ActiveRole;

        if (role == AppRoles.Student)
        {
            var student = await MyStudentAsync();
            if (student is null || student.ClassroomId != session.ClassroomId)
                return NotFound("این کلاس به شما تخصیص نیافته است.");
            // گیت اصلی: ورود دانش‌آموز فقط پس از تأیید حضور معلم
            if (session.Status != VirtualSessionStatus.Live || session.TeacherJoinedAtUtc is null)
            {
                ViewData["Session"] = session;
                return View("Waiting", session);
            }
            await RecordAttendanceAsync(session.Id, UserId!.Value, VirtualAttendanceRole.Student);
            ViewData["Session"] = session;
            ViewData["JoinUrl"] = await ResolveViewerUrlAsync(session);
            return View("JoinStudent", session);
        }

        if (!await CanManageSessionAsync(session)) return Forbid();
        if (string.IsNullOrEmpty(session.ProviderMeetingId))
            await StartSessionCoreAsync(session);
        if (session.TeacherJoinedAtUtc is null)
        {
            session.TeacherJoinedAtUtc = DateTime.UtcNow;
            session.StudentAccessOpenedAtUtc = DateTime.UtcNow;
            session.Status = VirtualSessionStatus.Live;
            await db.SaveChangesAsync();
            await RecordAttendanceAsync(session.Id, UserId!.Value, VirtualAttendanceRole.Teacher);
        }
        ViewData["Session"] = session;
        ViewData["JoinUrl"] = session.ModeratorUrl;
        return View("JoinTeacher", session);
    }

    /// <summary>Polling سبک وضعیت جلسه (بدون درخواست پرمصرف).</summary>
    [HttpGet]
    public async Task<IActionResult> Status(Guid id)
    {
        var session = await db.VirtualClassSessions.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted);
        if (session is null) return NotFound();
        return Json(new { status = session.Status.ToString(), statusFa = VirtualClassServer.ToFa(session.Status), teacherJoined = session.TeacherJoinedAtUtc != null });
    }
    /// <summary>پایان جلسه توسط فرد مجاز: پایان در Provider + ثبت خروج + به‌روزرسانی تقویم.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EndSession(Guid id)
    {
        var session = await LoadSessionAsync(id);
        if (session is null) return NotFound();
        if (!await CanManageSessionAsync(session)) return Forbid();
        if (session.Status == VirtualSessionStatus.Ended) { TempData["Success"] = "جلسه قبلاً پایان یافته بود."; return RedirectToAction(nameof(Sessions)); }

        if (!string.IsNullOrEmpty(session.ProviderMeetingId))
            await providers.GetProvider(session.ProviderKind).EndMeetingAsync(session.ProviderMeetingId);

        session.Status = VirtualSessionStatus.Ended;
        session.EndedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var attends = await db.VirtualClassAttendances.IgnoreQueryFilters()
            .Where(a => a.SessionId == id && a.JoinedAtUtc != null && a.LeftAtUtc == null).ToListAsync();
        foreach (var a in attends)
        {
            a.LeftAtUtc = DateTime.UtcNow;
            a.DurationSeconds = (int)(DateTime.UtcNow - a.JoinedAtUtc.Value).TotalSeconds;
        }
        await db.SaveChangesAsync();
        await calendarSync.SyncVirtualSessionAsync(session.SchoolId, session.Id,
            session.Title ?? session.Classroom!.Name, ToUtc(session.ScheduledStartUtc),
            session.ScheduledEndUtc is DateTime se ? ToUtc(se) : null, false, "Student,Teacher");
        TempData["Success"] = "جلسه پایان یافت.";
        return RedirectToAction(nameof(Sessions));
    }

    /// <summary>ضبط جلسات (فقط کاربران مجاز — مدیر یا معلم همان جلسه).</summary>
    [HttpGet]
    public async Task<IActionResult> Recordings(Guid id)
    {
        var session = await LoadSessionAsync(id);
        if (session is null) return NotFound();
        if (!await CanManageSessionAsync(session)) return Forbid();
        if (string.IsNullOrEmpty(session.ProviderMeetingId)) return Json(Array.Empty<object>());
        var server = session.ServerId is Guid sid
            ? await db.VirtualClassServers.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.Id == sid && !v.IsDeleted)
            : null;
        if (server is { RecordingsEnabled: false }) return Json(Array.Empty<object>());
        var recs = await providers.GetProvider(session.ProviderKind).GetRecordingsAsync(session.ProviderMeetingId);
        return Json(recs.Select(r => new { r.RecordingId, r.Name }));
    }

    // ===================== کمک‌ها =====================

    private async Task<VirtualClassSession?> LoadSessionAsync(Guid id)
        => await db.VirtualClassSessions.IgnoreQueryFilters()
            .Include(s => s.Classroom).Include(s => s.Subject).Include(s => s.TeacherStaff)
            .FirstOrDefaultAsync(s => s.Id == id && s.SchoolId == SchoolId && !s.IsDeleted);

    private async Task<bool> CanManageSessionAsync(VirtualClassSession session)
    {
        if (await IsStaffManagerAsync()) return true;
        var staff = await MyStaffAsync();
        return staff is not null && session.TeacherStaffId == staff.Id;
    }

    private async Task<string?> ResolveViewerUrlAsync(VirtualClassSession session)
    {
        if (!string.IsNullOrEmpty(session.ProviderMeetingId))
        {
            var info = await providers.GetProvider(session.ProviderKind).GetMeetingAsync(session.ProviderMeetingId);
            if (info?.ViewerUrl is string v) return v;
        }
        return session.ModeratorUrl;
    }

    private async Task RecordAttendanceAsync(Guid sessionId, Guid userId, VirtualAttendanceRole role)
    {
        var existing = await db.VirtualClassAttendances.IgnoreQueryFilters()
            .FirstOrDefaultAsync(a => a.SessionId == sessionId && a.UserId == userId);
        if (existing is null)
        {
            db.VirtualClassAttendances.Add(new VirtualClassAttendance
            {
                SchoolId = SchoolId!.Value, SessionId = sessionId, UserId = userId, Role = role,
                JoinedAtUtc = DateTime.UtcNow, Source = "ServerSide",
            });
            await db.SaveChangesAsync();
        }
        // ورود تکراری: فقط اولین ورود ثبت می‌شود (کلیک مجدد حضور جدید نمی‌سازد)
    }
}
