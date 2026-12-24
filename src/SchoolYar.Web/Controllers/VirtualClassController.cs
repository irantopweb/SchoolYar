using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Services;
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
    ICalendarSyncService calendarSync,
    SchoolYar.Web.Services.IBellScheduleService bellSchedule) : Controller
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
        // مقایسه با مبنای UTC واقعی (ScheduledStartUtc/EndUtc اکنون UTC واقعی‌اند — Phase 3.2 §2)
        var nowUtc = DateTime.UtcNow;
        var abandoned = await db.VirtualClassSessions.IgnoreQueryFilters()
            .Where(s => s.Status == VirtualSessionStatus.Live && s.EndedAtUtc == null
                        && ((s.ScheduledEndUtc != null && s.ScheduledEndUtc < nowUtc.AddHours(-1))
                            || (s.ScheduledEndUtc == null && s.ScheduledStartUtc < nowUtc.AddHours(-3))))
            .ToListAsync();
        foreach (var s in abandoned)
        {
            s.Status = VirtualSessionStatus.Ended;
            s.EndedAtUtc = DateTime.UtcNow;
        }
        if (abandoned.Count > 0)
        {
            await db.SaveChangesAsync();
            // Phase 4 §12: رویداد تقویم جلسات رهاشدهٔ پایان‌یافته نیز لغو می‌شود
            // تا به‌عنوان «رویداد آینده/فعال» نمایش داده نشوند (فیلتر تقویم فقط Planned را نشان می‌دهد).
            foreach (var s in abandoned)
                await calendarSync.SyncVirtualSessionAsync(s.SchoolId, s.Id,
                    s.Title ?? "کلاس مجازی", s.ScheduledStartUtc, s.ScheduledEndUtc, false, "Student,Teacher");
        }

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
        public string StartJalali => PersianDateHelper.ToJalaliDateTimeString(ScheduledStartUtc);
        public string? EndJalali => ScheduledEndUtc is DateTime e
            ? PersianDateHelper.ToJalaliDateTimeString(e) : null;
        public string DurationFa => ScheduledEndUtc is DateTime e
            ? $"{Math.Max(1, (int)(e - ScheduledStartUtc).TotalMinutes)} دقیقه" : "—";
    }
    // ===================== ایجاد جلسه =====================

    [HttpGet]
    [HasPermission(Permissions.VirtualClassManage)]
    public async Task<IActionResult> CreateSession()
    {
        var model = new SchoolYar.Web.ViewModels.CreateSessionViewModel();
        await FillCreateSessionModelAsync(model);
        return View(model);
    }

    /// <summary>
    /// پر کردن فهرست‌های فرم ایجاد جلسه با دادهٔ واقعی:
    /// - مدیر/معاون: همهٔ کلاس‌ها، دروس و معلمان فعال مدرسه.
    /// - معلم (غیرمدیر): فقط کلاس‌ها و درس‌هایی که طبق برنامه هفتگی مسئول تدریس آن‌هاست.
    /// </summary>
    private async Task FillCreateSessionModelAsync(SchoolYar.Web.ViewModels.CreateSessionViewModel model)
    {
        var sid = SchoolId;
        if (sid is null) return;

        var isManager = await IsStaffManagerAsync();
        model.IsTeacherOnly = !isManager;
        var myStaff = isManager ? null : await MyStaffAsync();

        var classroomQuery = db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SchoolId == sid && c.IsActive && !c.IsDeleted);
        var subjectQuery = db.Subjects.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && s.IsActive && !s.IsDeleted);

        if (!isManager)
        {
            if (myStaff is null)
            {
                model.ClassroomsEmptyReason = "پروفایل کارمندی فعال برای شما یافت نشد؛ برای ثبت جلسه با مدیر مدرسه تماس بگیرید.";
                model.SubjectsEmptyReason = model.ClassroomsEmptyReason;
                model.TeachersEmptyReason = model.ClassroomsEmptyReason;
            }
            else
            {
                // فقط کلاس‌ها/دروس/معلمانِ تخصیص‌یافته به همین معلم در برنامه هفتگی
                var mySlots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
                    .Where(s => s.SchoolId == sid && s.TeacherStaffId == myStaff.Id && !s.IsDeleted)
                    .Select(s => new { s.ClassroomId, s.SubjectId }).ToListAsync();
                var myClassIds = mySlots.Select(s => s.ClassroomId).Distinct().ToList();
                var mySubjectIds = mySlots.Select(s => s.SubjectId).Distinct().ToList();

                var cls = await classroomQuery.Where(c => myClassIds.Contains(c.Id))
                    .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
                    .Select(c => new { c.Id, c.Name, c.GradeLevel }).ToListAsync();
                model.Classrooms = cls.Select(c => new SchoolYar.Web.ViewModels.VcClassOption { Id = c.Id, Name = c.Name, GradeLevel = c.GradeLevel }).ToList();
                if (model.Classrooms.Count == 0)
                    model.ClassroomsEmptyReason = "طبق برنامه هفتگی، کلاسی به تدریس شما تخصیص نیافته است. برای ثبت جلسه ابتدا از «برنامه هفتگی و تخصیص معلم» کلاس خود را ثبت کنید.";

                var sub = await subjectQuery.Where(s => mySubjectIds.Contains(s.Id))
                    .OrderBy(s => s.Name).Select(s => new { s.Id, s.Name }).ToListAsync();
                model.Subjects = sub.Select(s => new SchoolYar.Web.ViewModels.VcSubjectOption { Id = s.Id, Name = s.Name }).ToList();
                if (model.Subjects.Count == 0)
                    model.SubjectsEmptyReason = "درسی مطابق برنامه هفتگی به شما تخصیص نیافته است.";

                model.Teachers = [new SchoolYar.Web.ViewModels.VcTeacherOption { Id = myStaff.Id, Name = myStaff.FirstName + " " + myStaff.LastName }];
            }
        }
        else
        {
            var cls = await classroomQuery.OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
                .Select(c => new { c.Id, c.Name, c.GradeLevel }).ToListAsync();
            model.Classrooms = cls.Select(c => new SchoolYar.Web.ViewModels.VcClassOption { Id = c.Id, Name = c.Name, GradeLevel = c.GradeLevel }).ToList();
            if (model.Classrooms.Count == 0)
                model.ClassroomsEmptyReason = "کلاس فعالی در این مدرسه تعریف نشده است. از صفحه «پایه‌ها و کلاس‌ها» کلاس فعال کنید.";

            var sub = await subjectQuery.OrderBy(s => s.Name).Select(s => new { s.Id, s.Name }).ToListAsync();
            model.Subjects = sub.Select(s => new SchoolYar.Web.ViewModels.VcSubjectOption { Id = s.Id, Name = s.Name }).ToList();
            if (model.Subjects.Count == 0)
                model.SubjectsEmptyReason = "درسی تعریف نشده است. از صفحه «دروس» درس ثبت کنید.";

            var teachers = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.SchoolId == sid && s.IsActive && !s.IsDeleted)
                .OrderBy(s => s.FirstName)
                .Select(s => new { s.Id, Name = s.FirstName + " " + s.LastName }).ToListAsync();
            model.Teachers = teachers.Select(t => new SchoolYar.Web.ViewModels.VcTeacherOption { Id = t.Id, Name = t.Name }).ToList();
            if (model.Teachers.Count == 0)
                model.TeachersEmptyReason = "کارمندی ثبت نشده است. از صفحه «معلمان و کارکنان» کارمند ثبت کنید.";
        }

        model.GradeLevels = model.Classrooms.Select(c => c.GradeLevel).Distinct().OrderBy(g => g).ToList();

        // سرورهای کلاس مجازی — تمایز سرویس واقعی (BigBlueButton) و شبیه‌ساز توسعه
        var servers = await db.VirtualClassServers.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.SchoolId == sid && v.IsActive && !v.IsDeleted)
            .Select(v => new { v.Id, v.Title, v.ProviderKind }).ToListAsync();
        model.Servers = servers.Select(v => new SchoolYar.Web.ViewModels.VcServerOption
        {
            Id = v.Id,
            Title = v.Title,
            ProviderFa = VirtualClassServer.ToFa(v.ProviderKind),
            IsReal = v.ProviderKind == VirtualProviderKind.BigBlueButton,
        }).ToList();
        model.HasNoRealServer = !model.Servers.Any(s => s.IsReal);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [HasPermission(Permissions.VirtualClassManage)]
    public async Task<IActionResult> CreateSession(SchoolYar.Web.ViewModels.CreateSessionViewModel form)
    {
        if (form.ClassroomId is null || form.ClassroomId == Guid.Empty) { TempData["Error"] = "کلاس الزامی است."; return RedirectToAction(nameof(Sessions)); }
        // الزام معلم معتبر + درس/عنوان مشخص
        if (form.TeacherStaffId is null || form.TeacherStaffId == Guid.Empty)
        {
            TempData["Error"] = "تعیین معلم (مسئول جلسه) الزامی است.";
            await FillCreateSessionModelAsync(form);
            return View(nameof(CreateSession), form);
        }
        if ((form.SubjectId is null || form.SubjectId == Guid.Empty) && string.IsNullOrWhiteSpace(form.Title))
        {
            TempData["Error"] = "درس یا عنوان آموزشی مشخص برای جلسه الزامی است.";
            await FillCreateSessionModelAsync(form);
            return View(nameof(CreateSession), form);
        }
        // ترکیب تاریخ شمسی + ساعت شروع + مدت جلسه → زمان محلی شروع/پایان
        if (!PersianDateHelper.TryParseJalali(form.StartDateJalali, out var startDay))
        {
            TempData["Error"] = "تاریخ شروع معتبر نیست. لطفاً از قالب شمسی مانند ۱۴۰۵/۰۹/۲۵ استفاده کنید.";
            await FillCreateSessionModelAsync(form);
            return View(nameof(CreateSession), form);
        }
        // OR-06.3 TASK 01: پارس ساعت با زیرساخت مشترک (ارقام فارسی/عربی پذیرفته؛ ورودی نامعتبر → پیام فارسی، نه مقدار ساختگی)
        if (!PersianDateHelper.TryParseTimeOfDay(form.StartTime, out var startTime) || startTime == default)
        {
            TempData["Error"] = "ساعت شروع معتبر نیست. لطفاً مانند 08:00 وارد کنید.";
            await FillCreateSessionModelAsync(form);
            return View(nameof(CreateSession), form);
        }
        var duration = form.DurationMinutes is > 0 and <= 480 ? form.DurationMinutes : 60;
        var startLocal = startDay.Date + startTime;
        var endLocal = startLocal.AddMinutes(duration);

        // کنترل تداخل: جلسهٔ هم‌پوشان فعال برای همین کلاس مجاز نیست (مقایسه با UTC واقعی)
        var newStart = PersianDateHelper.LocalToUtc(startLocal);
        var newEnd = PersianDateHelper.LocalToUtc(endLocal);
        var activeStatuses = new[] { VirtualSessionStatus.Scheduled, VirtualSessionStatus.WaitingForTeacher, VirtualSessionStatus.Live };
        var hasConflict = await db.VirtualClassSessions.IgnoreQueryFilters().AnyAsync(s =>
            s.ClassroomId == form.ClassroomId && !s.IsDeleted && activeStatuses.Contains(s.Status)
            && s.ScheduledStartUtc < newEnd
            && newStart < (s.ScheduledEndUtc ?? s.ScheduledStartUtc.AddHours(2)));
        if (hasConflict)
        {
            TempData["Error"] = "برای این کلاس جلسهٔ هم‌پوشان فعال (زمان‌بندی‌شده/در انتظار/جریان) وجود دارد — زمان دیگری انتخاب کنید.";
            await FillCreateSessionModelAsync(form);
            return View(nameof(CreateSession), form);
        }
        var server = form.ServerId is Guid sid0
            ? await db.VirtualClassServers.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.Id == sid0 && v.SchoolId == SchoolId && !v.IsDeleted)
            : await db.VirtualClassServers.IgnoreQueryFilters().FirstOrDefaultAsync(v => v.SchoolId == SchoolId && v.IsActive && !v.IsDeleted);
        var session = new VirtualClassSession
        {
            SchoolId = SchoolId!.Value,
            ServerId = server?.Id,
            ClassroomId = form.ClassroomId.Value,
            SubjectId = form.SubjectId,
            TeacherStaffId = form.TeacherStaffId,
            Title = form.Title,
            // قرارداد زمانی Phase 3.2 §2: ستون‌های *Utc باید UTC واقعی باشند
            ScheduledStartUtc = newStart,
            ScheduledEndUtc = newEnd,
            Status = VirtualSessionStatus.Scheduled,
            ProviderKind = server?.ProviderKind ?? VirtualProviderKind.Mock,
            CreatedByUserId = UserId,
        };
        db.VirtualClassSessions.Add(session);
        await db.SaveChangesAsync();
        await calendarSync.SyncVirtualSessionAsync(session.SchoolId, session.Id,
            session.Title ?? session.Classroom!.Name, session.ScheduledStartUtc,
            session.ScheduledEndUtc, true, "Student,Teacher");
        TempData["Success"] = "جلسه ثبت شد. معلم با «شروع کلاس» جلسه را ایجاد و وارد می‌شود.";
        return RedirectToAction(nameof(Sessions));
    }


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
            session.Subject?.Name, session.Title, session.ScheduledStartUtc,
            session.ScheduledEndUtc is DateTime se ? se : null,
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
            // OR-06.1 TASK 02: روز تعطیل رسمی ⇒ برگزاری/ورود مجاز نیست (منبع مشترک: ساعت‌بندی/استثناها)
            var sessionDateRow = PersianDateHelper.UtcToLocal(session.ScheduledStartUtc);
            var sessionDate = sessionDateRow.Date;
            var patternForDay = await bellSchedule.GetDayPatternAsync(session.SchoolId, null,
                ((int)sessionDate.DayOfWeek + 1) % 7, sessionDate);
            if (patternForDay.IsHoliday)
            {
                ViewData["Session"] = session;
                ViewData["HolidayNote"] = "این روز تعطیل رسمی است؛ جلسهٔ مجازی در روز تعطیل برگزار نمی‌شود.";
                return View("SessionClosed", session);
            }
            // جلسهٔ پایان‌یافته/لغوشده/ناموفق: دیگر ورود فعال ندارد — صفحهٔ وضعیت بسته
            if (session.Status is VirtualSessionStatus.Ended or VirtualSessionStatus.Cancelled or VirtualSessionStatus.Failed)
            {
                ViewData["Session"] = session;
                return View("SessionClosed", session);
            }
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
        // OR-06.1 TASK 02: در روز تعطیل رسمی، شروع/ورود معلم نیز مسدود است
        var tSessionDate = PersianDateHelper.UtcToLocal(session.ScheduledStartUtc).Date;
        var tPattern = await bellSchedule.GetDayPatternAsync(session.SchoolId, null,
            ((int)tSessionDate.DayOfWeek + 1) % 7, tSessionDate);
        if (tPattern.IsHoliday)
        {
            ViewData["Session"] = session;
            ViewData["HolidayNote"] = "این روز تعطیل رسمی است؛ جلسهٔ مجازی در روز تعطیل برگزار نمی‌شود.";
            return View("SessionClosed", session);
        }
        // مدیریت: جلسهٔ پایان‌یافته/لغوشده فقط از طریق صفحهٔ جزئیات قابل بررسی است
        if (session.Status is VirtualSessionStatus.Ended or VirtualSessionStatus.Cancelled or VirtualSessionStatus.Failed)
            return RedirectToAction(nameof(Details), new { id });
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
            session.Title ?? session.Classroom!.Name, session.ScheduledStartUtc,
            session.ScheduledEndUtc is DateTime se ? se : null, false, "Student,Teacher");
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

    /// <summary>جزئیات جلسه (چرخه عمر): مدت، شرکت‌کنندگان، گزارش حضور و فایل ضبط‌شده در صورت وجود.</summary>
    [HttpGet]
    public async Task<IActionResult> Details(Guid id)
    {
        var session = await LoadSessionAsync(id);
        if (session is null) return NotFound();
        if (!await CanManageSessionAsync(session))
        {
            // دانش‌آموز فقط جزئیات جلسهٔ کلاس خودش را می‌بیند (بدون لینک ورود)
            if (ActiveRole == AppRoles.Student)
            {
                var student = await MyStudentAsync();
                if (student is null || student.ClassroomId != session.ClassroomId) return NotFound();
            }
            else return Forbid();
        }

        var model = new SchoolYar.Web.ViewModels.SessionDetailsViewModel
        {
            Id = session.Id,
            Title = session.Title ?? session.Classroom!.Name,
            ClassName = session.Classroom!.Name,
            SubjectName = session.Subject?.Name,
            TeacherName = session.TeacherStaff is null ? null : session.TeacherStaff.FirstName + " " + session.TeacherStaff.LastName,
            StatusFa = VirtualClassServer.ToFa(session.Status),
            Badge = VirtualClassServer.BadgeClass(session.Status),
            ProviderFa = VirtualClassServer.ToFa(session.ProviderKind),
            StartJalali = PersianDateHelper.ToJalaliDateTimeString(session.ScheduledStartUtc),
            EndJalali = session.ScheduledEndUtc is DateTime e ? PersianDateHelper.ToJalaliDateTimeString(e) : null,
            TeacherJoined = session.TeacherJoinedAtUtc is not null,
            FailureReason = session.FailureReason ?? session.CancelledReason,
            CanManage = await CanManageSessionAsync(session),
        };
        var actualEnd = session.EndedAtUtc ?? session.ScheduledEndUtc;
        if (actualEnd is DateTime ae)
            model.DurationFa = $"{Math.Max(1, (int)(ae - session.ScheduledStartUtc).TotalMinutes)} دقیقه";

        // شرکت‌کنندگان (در صورت وجود داده) — فقط برای مدیر/معلم جلسه
        if (model.CanManage)
        {
            var attends = await db.VirtualClassAttendances.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.SessionId == id)
                .Select(a => new { a.UserId, a.Role, a.JoinedAtUtc, a.LeftAtUtc, a.DurationSeconds })
                .ToListAsync();
            // Resolve names in two batched lookups (no N+1). UserId is non-nullable Guid.
            var userIds = attends.Select(a => a.UserId).Distinct().ToList();
            var studentNames = await db.Students.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.UserId != null && userIds.Contains(s.UserId!.Value))
                .ToDictionaryAsync(s => s.UserId!.Value, s => s.FirstName + " " + s.LastName);
            var staffNames = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
                .Where(st => st.UserId != null && userIds.Contains(st.UserId!.Value))
                .ToDictionaryAsync(st => st.UserId!.Value, st => st.FirstName + " " + st.LastName);
            model.Participants = attends.Select(a => new SchoolYar.Web.ViewModels.SessionParticipantRow
            {
                Name = studentNames.TryGetValue(a.UserId, out var sn) ? sn
                     : staffNames.TryGetValue(a.UserId, out var fn) ? fn : "کاربر سامانه",
                RoleFa = a.Role == VirtualAttendanceRole.Teacher ? "معلم" : "دانش‌آموز",
                JoinedJalali = a.JoinedAtUtc is DateTime j ? PersianDateHelper.ToJalaliDateTimeString(j) : "—",
                LeftJalali = a.LeftAtUtc is DateTime l ? PersianDateHelper.ToJalaliDateTimeString(l) : null,
                DurationFa = a.DurationSeconds is int ds ? $"{Math.Max(1, ds / 60)} دقیقه" : null,
            }).ToList();
        }

        // فایل ضبط‌شده در صورت وجود (فقط مدیر/معلم + سرور با ضبط فعال)
        if (model.CanManage && !string.IsNullOrEmpty(session.ProviderMeetingId))
        {
            var server = session.ServerId is Guid sid2
                ? await db.VirtualClassServers.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(v => v.Id == sid2 && !v.IsDeleted)
                : null;
            if (server is not { RecordingsEnabled: false })
            {
                try
                {
                    var recs = await providers.GetProvider(session.ProviderKind).GetRecordingsAsync(session.ProviderMeetingId);
                    model.Recordings = recs.Select(r => new SchoolYar.Web.ViewModels.SessionRecordingRow { RecordingId = r.RecordingId, Name = r.Name }).ToList();
                }
                catch { /* سرویس ضبط در دسترس نیست */ }
            }
        }

        ViewData["Session"] = session;
        return View(model);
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
