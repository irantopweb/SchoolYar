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
/// پرتال حرفه‌ای معلم (Phase 3.2 §5) — میز کار روزانه: برنامهٔ امروز، تصحیح،
/// دفتر نمرات دیجیتال، حضور و غیاب سریع، کلاس‌های من و جلسات والدین.
/// </summary>
[Authorize]
[HasPermission(Permissions.ScheduleView)]
public class TeacherPortalController(
    SchoolYarDbContext db,
    IAuditService auditService,
    SchoolYar.Web.Services.IEducationAccessService access,
    SchoolYar.Web.Services.IBellScheduleService bellSchedule,
    ICalendarSyncService calendarSync,
    IParentMeetingWorkflowService meetingWorkflow) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private string ActiveRole => User.FindFirst("active_role")?.Value ?? "";

    /// <summary>پرتال معلم فقط برای کادر آموزشی/اداری (نه دانش‌آموز/والد).</summary>
    private bool IsStaffView() => CalendarRules.IsStaffRole(ActiveRole);

    private async Task<StaffMember?> MyStaffAsync()
    {
        var uid = UserId;
        if (uid is null) return null;
        return await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == uid && !s.IsDeleted);
    }

    /// <summary>شناسهٔ کلاس‌هایی که معلم آن‌ها را تدریس می‌کند (از طریق برنامهٔ هفتگی).</summary>
    private async Task<List<Guid>> MyClassroomIdsAsync(Guid staffId) =>
        await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staffId && !s.IsDeleted)
            .Select(s => s.ClassroomId).Distinct().ToListAsync();

    /// <summary>
    /// تکالیف مرتبط با معلم (OR-06 TASK 01): ساختهٔ خودِ معلم، یا تکلیفی که درس آن را در یکی از
    /// کلاس‌های هدف تدریس می‌کند. صرفِ وجود کلاس در برنامهٔ هفتگی معلم، دسترسی به تکالیف سایر
    /// دروس همان کلاس نمی‌دهد (همان سیاست مشترک IEducationAccessService در /Homework و دفتر نمرات).
    /// </summary>
    private async Task<List<Homework>> MyHomeworksAsync(Guid staffId, Guid? userId)
    {
        // OR-06.1 TASK 01: همان سیاست مشترک دسترسی (مالکیت یا تدریس جفت درس/کلاس) — بدون اختلاف با Authorization مقصد
        var ids = await access.AccessibleHomeworkIdsAsync(ActiveRole, userId);
        return await db.Homeworks.IgnoreQueryFilters().AsNoTracking()
            .Include(h => h.Subject)
            .Where(h => !h.IsDeleted
                        && h.Status != HomeworkStatus.Draft && h.Status != HomeworkStatus.Scheduled
                        && ids.Contains(h.Id))
            .OrderByDescending(h => h.CreatedAt)
            .ToListAsync();
    }

    // ===================== داشبورد =====================

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        if (!IsStaffView()) return Forbid();
        var staff = await MyStaffAsync();
        ViewData["TeacherName"] = staff is null ? null : staff.FirstName + " " + staff.LastName;
        if (staff is null) return View(); // ساختار کامل + راهنمای شروع

        var today = PersianDateHelper.TodayInTimeZone();
        int engineDay = ((int)today.DayOfWeek + 1) % 7;
        var classroomIds = await MyClassroomIdsAsync(staff.Id);

        // OR-06 TASK 03/04: ساعت‌ها و زنگ جاری از ساعت‌بندی واقعی مدرسه (بدون عدد ثابت ۷ صبح / ۹۰ دقیقه)
        var bellPattern = await bellSchedule.GetDayPatternAsync(SchoolId, null, engineDay, today);
        var bellRows = bellPattern.Rows;
        var bell = await bellSchedule.GetNowAsync(SchoolId, null, engineDay, today);
        int currentPeriod = bell.CurrentPeriod ?? -1;
        static string Fmt(TimeSpan t) => $"{t.Hours:00}:{t.Minutes:00}";
        var todaySlots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staff.Id && s.DayOfWeek == engineDay && !s.IsDeleted)
            .OrderBy(s => s.PeriodIndex)
            .Select(s => new TodaySlot { Period = s.PeriodIndex, Subject = s.Subject!.Name, Classroom = s.Classroom!.Name, ClassroomId = s.ClassroomId })
            .ToListAsync();
        // رکوردهای حضور امروز (هم برای تأیید برگزاری زنگ‌ها و هم کلاس‌های نیازمند حضور)
        var dateOnly = today.Date;
        var markedStudentIds = await db.AttendanceRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.Date == dateOnly && !a.IsDeleted).Select(a => a.StudentId).ToListAsync();
        var markedClassroomIds = await db.AttendanceRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.Date == dateOnly && !a.IsDeleted).Select(a => a.ClassroomId).Distinct().ToListAsync();

        var nowLocalT = PersianDateHelper.UtcToLocal(DateTime.UtcNow).TimeOfDay;
        foreach (var ts in todaySlots)
        {
            var w = BellScheduleResolver.LessonWindow(bellRows, ts.Period);
            ts.StartFa = w is null ? "" : Fmt(w.Value.Start);
            ts.EndFa = w is null ? "" : Fmt(w.Value.End);
            // OR-06.1 TASK 02: وضعیت دقیق زنگ (زمان‌بندی‌نشده/پیش رو/در حال برگزاری/پایان تأییدنشده/برگزارشده/تعطیل)
            var st = BellScheduleTimingRules.LessonState(bellRows, ts.Period, nowLocalT,
                isHoliday: bellPattern.IsHoliday,
                attendanceConfirmed: markedClassroomIds.Contains(ts.ClassroomId));
            ts.StatusFa = LessonTimeStateFa.ToFa(st);
            ts.StatusClass = LessonTimeStateFa.BadgeClass(st);
        }
        var dayWindow = BellScheduleTimingRules.DayWindow(bellRows);
        ViewData["DayWindowFa"] = dayWindow is null ? null : $"{Fmt(dayWindow.Value.Start)} تا {Fmt(dayWindow.Value.End)}";

        // کلاس‌های نیازمند حضور و غیاب (OR-06.1 TASK 04):
        //  - هر کلاس فقط یک‌بار (حذف ردیف تکراری برای کلاسی که معلم چند زنگ دارد)
        //  - در روز تعطیل هیچ کلاسی نیازمند ثبت حضور نیست
        //  - پرس‌وجوی یکجای ترکیب کلاس‌ها (بدون N+1)
        var attendanceNeeded = new List<AttendanceNeedRow>();
        if (!bellPattern.IsHoliday)
        {
            var distinctClassrooms = todaySlots
                .GroupBy(s => s.ClassroomId)
                .Select(g => new { ClassroomId = g.Key, Classroom = g.First().Classroom })
                .ToList();
            var classIds = distinctClassrooms.Select(c => c.ClassroomId).ToList();
            var rosters = classIds.Count == 0
                ? new Dictionary<Guid, List<Guid>>()
                : (await db.Students.IgnoreQueryFilters().AsNoTracking()
                    .Where(s => s.ClassroomId != null && classIds.Contains(s.ClassroomId.Value)
                                && s.Status == StudentStatus.Active && !s.IsDeleted)
                    .Select(s => new { ClassroomId = s.ClassroomId!.Value, s.Id })
                    .ToListAsync())
                    .GroupBy(x => x.ClassroomId)
                    .ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());

            foreach (var c in distinctClassrooms)
            {
                var roster = rosters.TryGetValue(c.ClassroomId, out var r) ? r : new List<Guid>();
                if (roster.Count > 0 && !roster.All(markedStudentIds.Contains))
                    attendanceNeeded.Add(new AttendanceNeedRow { Classroom = c.Classroom, ClassroomId = c.ClassroomId });
            }
        }

        // تکالیف منتظر تصحیح + تحویل‌نشده‌ها
        var myHomeworks = await MyHomeworksAsync(staff.Id, UserId);
        var hwIds = myHomeworks.Select(h => h.Id).ToList();
        var pendingGradingCount = await db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => hwIds.Contains(s.HomeworkId) && !s.IsDeleted
                        && (s.Status == SubmissionStatus.Submitted || s.Status == SubmissionStatus.Late || s.Status == SubmissionStatus.UnderReview))
            .CountAsync();
        var notSubmittedCount = await db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => hwIds.Contains(s.HomeworkId) && !s.IsDeleted
                        && (s.Status == SubmissionStatus.NotSubmitted || s.Status == SubmissionStatus.Draft))
            .CountAsync();

        // پیام‌های جدید
        var messages = await db.Messages.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.RecipientUserId == staff.UserId && !m.IsRead)
            .OrderByDescending(m => m.CreatedAt).Take(6)
            .Select(m => new MessageRow { Title = m.Title, Body = m.Body, LinkUrl = m.LinkUrl, CreatedAt = m.CreatedAt })
            .ToListAsync();

        // کلاس‌های من
        var myClassrooms = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => classroomIds.Contains(c.Id) && c.IsActive && !c.IsDeleted)
            .Select(c => new ClassroomRow { Id = c.Id, Name = c.Name, GradeLevel = c.GradeLevel })
            .ToListAsync();

        // کلاس‌های مجازی پیش‌رو/جریان من
        var mySessions = await db.VirtualClassSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.TeacherStaffId == staff.Id && !v.IsDeleted
                        && (v.Status == VirtualSessionStatus.Scheduled || v.Status == VirtualSessionStatus.WaitingForTeacher || v.Status == VirtualSessionStatus.Live))
            .OrderBy(v => v.ScheduledStartUtc).Take(5)
            .Select(v => new SessionRow
            {
                Id = v.Id, Title = v.Title ?? v.Classroom!.Name,
                StartJalali = PersianDateHelper.ToJalaliDateTimeString(v.ScheduledStartUtc),
                StatusFa = VirtualClassServer.ToFa(v.Status), Badge = VirtualClassServer.BadgeClass(v.Status),
            }).ToListAsync();

        // درخواست‌های جلسهٔ والد منتظر پاسخ
        var pendingMeetings = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(m => !m.IsDeleted && (m.TeacherStaffId == staff.Id || m.TeacherStaffId == null)
                        && (m.Status == ParentMeetingStatus.Requested || m.Status == ParentMeetingStatus.UnderReview))
            .CountAsync();

        ViewData["TodaySlots"] = todaySlots;
        ViewData["CurrentPeriod"] = currentPeriod;
        ViewData["AttendanceNeeded"] = attendanceNeeded;
        ViewData["MyHomeworks"] = myHomeworks;
        ViewData["PendingGradingCount"] = pendingGradingCount;
        ViewData["NotSubmittedCount"] = notSubmittedCount;
        ViewData["Messages"] = messages;
        ViewData["MyClassrooms"] = myClassrooms;
        ViewData["MySessions"] = mySessions;
        ViewData["PendingMeetings"] = pendingMeetings;
        ViewData["TodayFa"] = PersianDateHelper.ToJalaliString(today);

        // OR-07.2.2 TASK 01: اقدامات پیگیری تخصیص‌یافته به این معلم و شمارش معوق‌ها/بازها (داده واقعی)
        var nowUtcDash = DateTime.UtcNow;
        var teacherActions = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
            .Include(a => a.Meeting).ThenInclude(m => m!.Student)
            .Where(a => a.OwnerKind == FollowUpOwnerKind.Staff && a.OwnerStaffId == staff.Id && !a.IsDeleted)
            .OrderByDescending(a => a.CreatedAt).Take(20).ToListAsync();
        ViewData["MyFollowUps"] = teacherActions
            .Where(a => !FollowUpWorkflow.IsFinal(a.Status)).ToList();
        ViewData["MyFollowUpsOverdueCount"] = teacherActions.Count(a => a.IsOverdue(nowUtcDash));
        ViewData["MyFollowUpsOpenCount"] = teacherActions.Count(a => a.IsOpen);
        // OR-08.2 TASK 05: فقط توصیه‌های مشاوره‌ای که صریحاً برای همین معلم منتشر شده‌اند (TargetStaffId == staff.Id یا null برای معلم ارجاع‌دهنده)
        var myRecommendations = await db.CounselingRecommendations.IgnoreQueryFilters().AsNoTracking()
            .Include(r => r.Case).ThenInclude(c => c!.Student)
            .Where(r => r.SchoolId == SchoolId && !r.IsDeleted && !r.IsRevoked
                        && r.Audience == CounselingAudience.Teacher
                        && (r.TargetStaffId == staff.Id || r.TargetStaffId == null)
                        && !r.Case!.IsDeleted)
            .OrderByDescending(r => r.PublishedAtUtc).Take(10).ToListAsync();
        ViewData["CounselingRecommendations"] = myRecommendations;
        return View();
    }

    // ===================== کلاس‌های من =====================

    [HttpGet]
    public async Task<IActionResult> Classes()
    {
        if (!IsStaffView()) return Forbid();
        var staff = await MyStaffAsync();
        if (staff is null) return RedirectToAction(nameof(Index));
        var classroomIds = await MyClassroomIdsAsync(staff.Id);
        var classrooms = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => classroomIds.Contains(c.Id) && c.IsActive && !c.IsDeleted)
            .Select(c => new ClassroomRow { Id = c.Id, Name = c.Name, GradeLevel = c.GradeLevel })
            .ToListAsync();
        ViewData["Classrooms"] = classrooms;
        return View();
    }

    /// <summary>صفحهٔ جامع کلاس: مشخصات، فهرست تصویری دانش‌آموزان و دسترسی ماژول‌ها.</summary>
    [HttpGet]
    public async Task<IActionResult> Class(Guid id)
    {
        if (!IsStaffView()) return Forbid();
        var classroom = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Include(c => c.AcademicYear)
            .FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted);
        if (classroom is null) return NotFound();

        var roster = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.ClassroomId == id && s.Status == StudentStatus.Active && !s.IsDeleted)
            .OrderBy(s => s.FileNumber)
            .Select(s => new RosterRow
            {
                Id = s.Id, Name = s.FirstName + " " + s.LastName, FileNumber = s.FileNumber,
                PhotoUrl = $"/Files/Photo?ownerType=Student&ownerId={s.Id}&thumb=true",
            }).ToListAsync();

        var classroomStr = id.ToString();
        var homeworks = await db.Homeworks.IgnoreQueryFilters().AsNoTracking()
            .Include(h => h.Subject)
            .Where(h => !h.IsDeleted && h.Status != HomeworkStatus.Draft && h.ClassroomIdsCsv.Contains(classroomStr))
            .OrderByDescending(h => h.CreatedAt).ToListAsync();

        var exams = await db.Exams.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.ClassroomId == id && !e.IsDeleted)
            .OrderByDescending(e => e.Date).Take(6)
            .Select(e => new ExamRow { Id = e.Id, Title = e.Title, Subject = e.Subject, DateJalali = PersianDateHelper.ToJalaliString(e.Date), MaxScore = e.MaxScore, SubjectId = e.SubjectId })
            .ToListAsync();

        // OR-06 TASK 01: صفحهٔ کلاس فقط فعالیت‌های دروس تحت تدریس معلم را نشان دهد (سیاست مشترک؛
        // آزمون قدیمی بدون SubjectId با نام درس تطبیق می‌یابد — همان قاعدهٔ دفتر نمرات)
        var (isTeacherC, staffIdC) = await access.GetTeacherScopeAsync(ActiveRole, UserId);
        if (isTeacherC && staffIdC is Guid tidC)
        {
            var taughtMapC = await access.TaughtSubjectsByClassroomAsync(tidC);
            var taughtIdsC = taughtMapC.GetValueOrDefault(id, []);
            var taughtNamesC = await db.Subjects.IgnoreQueryFilters().AsNoTracking()
                .Where(s => taughtIdsC.Contains(s.Id) && !s.IsDeleted)
                .Select(s => s.Name).ToListAsync();
            homeworks = homeworks.Where(h => taughtIdsC.Contains(h.SubjectId)).ToList();
            exams = exams.Where(e => (e.SubjectId is Guid es && taughtIdsC.Contains(es))
                                     || (e.SubjectId is null && taughtNamesC.Contains(e.Subject))).ToList();
        }

        ViewData["Classroom"] = classroom;
        ViewData["Roster"] = roster;
        ViewData["Homeworks"] = homeworks;
        ViewData["Exams"] = exams;
        return View();
    }

    // ===================== میز تصحیح تکالیف =====================

    /// <summary>میز تصحیح: فهرست دانش‌آموزان + نمایش پاسخ + نمره/بازخورد (ثبت از طریق /Homework/Grade).</summary>
    [HttpGet]
    public async Task<IActionResult> Grading(Guid id, Guid? studentId)
    {
        if (!IsStaffView()) return Forbid();
        var homework = await db.Homeworks.IgnoreQueryFilters().AsNoTracking()
            .Include(h => h.Subject)
            .FirstOrDefaultAsync(h => h.Id == id && !h.IsDeleted);
        if (homework is null) return NotFound();
        // TASK 02: سیاست مشترک دسترسی — معلم فقط میز تصحیح تکالیف کلاس/درس خود را ببیند
        if (!await access.CanManageHomeworkAsync(ActiveRole, UserId, homework)) return Forbid();

        var submissions = await db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.HomeworkId == id && !s.IsDeleted)
            .OrderBy(s => s.Student.FileNumber)
            .Select(s => new GradingRow
            {
                StudentId = s.StudentId,
                StudentName = s.Student.FirstName + " " + s.Student.LastName,
                FileNumber = s.Student.FileNumber,
                PhotoUrl = $"/Files/Photo?ownerType=Student&ownerId={s.StudentId}&thumb=true",
                Status = s.Status, StatusFa = HomeworkRules.ToFa(s.Status),
                TextAnswer = s.TextAnswer ?? s.DraftAnswer,
                SubmittedAtUtc = s.SubmittedAtUtc,
                IsLate = s.IsLate,
                Score = s.Score, Feedback = s.FeedbackPrivate,
            }).ToListAsync();

        var graded = submissions.Count(s => s.Status == SubmissionStatus.Graded || s.Status == SubmissionStatus.PublishedResult);
        // OR-07.1 TASK 01: تعداد «آمادهٔ انتشار» — نمره‌دارِ Graded که هنوز منتشر نشده (همان شرط PublishResults)
        var readyToPublish = submissions.Count(s => s.Status == SubmissionStatus.Graded && s.Score is not null);
        var selected = studentId is Guid sid
            ? submissions.FirstOrDefault(s => s.StudentId == sid)
            : submissions.FirstOrDefault(s => s.Score is null && s.Status is SubmissionStatus.Submitted or SubmissionStatus.Late or SubmissionStatus.UnderReview);

        ViewData["Homework"] = homework;
        ViewData["Submissions"] = submissions;
        ViewData["Selected"] = selected;
        ViewData["GradedCount"] = graded;
        ViewData["TotalCount"] = submissions.Count;
        ViewData["ReadyToPublishCount"] = readyToPublish;
        return View();
    }

    // ===================== دفتر نمرات دیجیتال =====================

    /// <summary>گزینهٔ فیلتر (سال تحصیلی یا درس) با نوع واقعی — OR-05 TASK A02.</summary>
    public sealed class FilterOption
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
    }

    /// <summary>جدول یکپارچه: دانش‌آموزان (ردیف) × فعالیت‌های ارزیابی (ستون) + وزن‌دهی.</summary>
    [HttpGet]
    public async Task<IActionResult> Gradebook(Guid id, Guid? yearId, int? term, Guid? subjectId, string avgMode = "simple")
    {
        if (!IsStaffView()) return Forbid();
        var classroomId = id; // مقدار مسیر "id" است؛ نام معنادار داخل اکشن حفظ می‌شود
        var classroom = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == classroomId && !c.IsDeleted);
        if (classroom is null) return NotFound();
        // TASK 02/07: معلم فقط دفتر نمرات کلاس‌های تحت تدریس خود را ببیند؛ مدیر/کادر همه را
        if (!await access.CanAccessClassroomAsync(ActiveRole, UserId, classroomId)) return Forbid();

        var students = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.ClassroomId == classroomId && s.Status == StudentStatus.Active && !s.IsDeleted)
            .OrderBy(s => s.FileNumber)
            .Select(s => new GradebookStudentRow { Id = s.Id, Name = s.FirstName + " " + s.LastName, FileNumber = s.FileNumber })
            .ToListAsync();

        // ===== OR-04 TASK 07 / OR-05 TASK A02+A03: فیلترهای سال/ترم/درس + محدودهٔ مجاز معلم =====
        var displayYearId = yearId ?? await SchoolYar.Web.Services.AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, SchoolId!.Value, db);
        ViewData["DisplayYearId"] = displayYearId;
        // OR-05 TASK A02: نوع واقعی (FilterOption) به‌جای لیست ناشناس — cast ویو به List<dynamic> شکست می‌خورد و فیلتر خالی بود.
        var yearList = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
            .Where(y => y.SchoolId == SchoolId && !y.IsDeleted)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new { y.Id, y.Title }).ToListAsync();
        ViewData["YearOptions"] = yearList.Select(y => new FilterOption { Id = y.Id, Title = y.Title }).ToList();
        var termOptions = new (int Value, string Label)[] { (0, "همه"), (1, "نوبت اول"), (2, "نوبت دوم"), (3, "ارزشیابی مستمر") };
        ViewData["TermOptions"] = termOptions;
        ViewData["SelectedTerm"] = term ?? 0;

        // OR-05 TASK A03: تعیین محدودهٔ تدریس معلم برای این کلاس (سیاست مشترک EducationAccessService).
        var (isTeacherScoped, teacherStaffId) = await access.GetTeacherScopeAsync(ActiveRole, UserId);
        ViewData["IsTeacherScoped"] = isTeacherScoped;
        List<Guid> allowedSubjectIds = [];
        List<string> allowedSubjectNames = [];
        if (isTeacherScoped && teacherStaffId is Guid tid)
        {
            var taughtMap = await access.TaughtSubjectsByClassroomAsync(tid);
            allowedSubjectIds = taughtMap.GetValueOrDefault(classroomId, []);
            allowedSubjectNames = await db.Subjects.IgnoreQueryFilters().AsNoTracking()
                .Where(s => allowedSubjectIds.Contains(s.Id) && !s.IsDeleted)
                .Select(s => s.Name).ToListAsync();
        }

        // گزینه‌های درس: معلم فقط دروس تدریس‌شده در همین کلاس؛ مدیر/کادر دروس برنامهٔ هفتگی کلاس (fallback همهٔ دروس).
        List<FilterOption> subjectOptions;
        if (isTeacherScoped)
        {
            var taughtSubjects = await db.Subjects.IgnoreQueryFilters().AsNoTracking()
                .Where(s => allowedSubjectIds.Contains(s.Id) && !s.IsDeleted)
                .OrderBy(s => s.Name)
                .Select(s => new { s.Id, s.Name }).ToListAsync();
            subjectOptions = taughtSubjects.Select(s => new FilterOption { Id = s.Id, Title = s.Name }).ToList();
        }
        else
        {
            var scheduledIds = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.ClassroomId == classroomId && !s.IsDeleted)
                .Select(s => s.SubjectId).Distinct().ToListAsync();
            var subjectQuery = db.Subjects.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.SchoolId == SchoolId && !s.IsDeleted);
            subjectQuery = scheduledIds.Count > 0 ? subjectQuery.Where(s => scheduledIds.Contains(s.Id)) : subjectQuery.Where(s => s.IsActive);
            var subjList = await subjectQuery.OrderBy(s => s.Name).Select(s => new { s.Id, s.Name }).ToListAsync();
            subjectOptions = subjList.Select(s => new FilterOption { Id = s.Id, Title = s.Name }).ToList();
        }
        ViewData["SubjectOptions"] = subjectOptions;
        ViewData["SelectedSubjectId"] = subjectId;
        ViewData["AvgMode"] = avgMode == "weighted" ? "weighted" : "simple";

        // فعالیت‌ها: آزمون‌های کلاس (با فیلتر سال/ترم/درس) + تکالیف کلاس (با فیلتر درس)
        var examQuery = db.Exams.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.ClassroomId == classroomId && !e.IsDeleted);
        if (displayYearId is Guid dy) examQuery = examQuery.Where(e => e.AcademicYearId == dy);
        if (term is int t && t > 0)
        {
            examQuery = t switch
            {
                1 => examQuery.Where(e => e.Type == ExamType.Midterm),
                2 => examQuery.Where(e => e.Type == ExamType.Final),
                3 => examQuery.Where(e => e.Type != ExamType.Midterm && e.Type != ExamType.Final),
                _ => examQuery,
            };
        }
        if (subjectId is Guid sidF) examQuery = examQuery.Where(e => e.SubjectId == sidF);
        var examRaw = await examQuery
            .OrderBy(e => e.Date)
            .Select(e => new ActivityColumn { Id = e.Id, Kind = "exam", Label = e.Title + " (" + e.Subject + ")", MaxScore = e.MaxScore, Type = ExamType.Continuous, SubjectId = e.SubjectId, SubjectName = e.Subject })
            .ToListAsync();
        // نوع آزمون برای برچسب ترم (استنتاج نوبت از نوع ارزشیابی)
        var examTypeMap = await examQuery.Select(e => new { e.Id, e.Type }).ToListAsync();
        foreach (var c in examRaw)
            c.Type = examTypeMap.FirstOrDefault(x => x.Id == c.Id)?.Type ?? ExamType.Continuous;

        var classroomStr = classroomId.ToString();
        var hwQuery = db.Homeworks.IgnoreQueryFilters().AsNoTracking()
            .Where(h => !h.IsDeleted && h.Status != HomeworkStatus.Draft && h.ClassroomIdsCsv.Contains(classroomStr));
        if (subjectId is Guid sidH) hwQuery = hwQuery.Where(h => h.SubjectId == sidH);
        var hwList = await hwQuery
            .OrderBy(h => h.DueAtUtc)
            .Select(h => new ActivityColumn { Id = h.Id, Kind = "homework", Label = h.Title, MaxScore = h.MaxScore, SubjectId = h.SubjectId, SubjectName = h.Subject!.Name })
            .ToListAsync();

        // OR-05 TASK A03: ستون‌های دفتر نمرات فقط فعالیت‌های مجاز همان معلم را نشان دهد (نمایش، نه فقط ذخیره).
        var columns = ApplyTeacherSubjectScope(examRaw, hwList, isTeacherScoped, allowedSubjectIds, allowedSubjectNames);

        // نمرات: امتحان‌ها از Scores و تکالیف از HomeworkSubmissions — فقط برای ستون‌های نمایان (محدودهٔ مجاز)
        var examIds = columns.Where(c => c.Kind == "exam").Select(c => c.Id).ToList();
        var hwIds = columns.Where(c => c.Kind == "homework").Select(c => c.Id).ToList();
        var studentIds = students.Select(s => s.Id).ToList();
        var examScores = await db.Scores.IgnoreQueryFilters().AsNoTracking()
            .Where(sc => examIds.Contains(sc.ExamId) && studentIds.Contains(sc.StudentId) && !sc.IsDeleted)
            .Select(sc => new { sc.ExamId, sc.StudentId, sc.ScoreValue }).ToListAsync();
        var hwScores = await db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => hwIds.Contains(s.HomeworkId) && studentIds.Contains(s.StudentId) && !s.IsDeleted && s.Score != null)
            .Select(s => new { s.HomeworkId, s.StudentId, Score = s.Score!.Value }).ToListAsync();

        foreach (var st in students)
            foreach (var col in columns)
                st.Scores[col.Id] = col.Kind == "exam"
                    ? examScores.FirstOrDefault(x => x.ExamId == col.Id && x.StudentId == st.Id)?.ScoreValue
                    : hwScores.FirstOrDefault(x => x.HomeworkId == col.Id && x.StudentId == st.Id)?.Score;

        var config = await db.GradebookConfigs.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(g => g.ClassroomId == classroomId && !g.IsDeleted);
        ViewData["Classroom"] = classroom;
        ViewData["Students"] = students;
        ViewData["Columns"] = columns;
        ViewData["Config"] = config;
        // OR-04 TASK 07: وزن مؤثر هر گروه برای میانگین وزنی (جمع وزن‌ها ≠ ۱۰۰ → نرمال‌سازی)
        var hwW = config?.HomeworkWeight ?? 30; var exW = config?.ExamWeight ?? 50;
        ViewData["HomeworkWeight"] = hwW; ViewData["ExamWeight"] = exW;
        return View();
    }

    /// <summary>ذخیرهٔ یک نمره در دفتر نمرات (نمرهٔ آزمون یا تکلیف).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GradebookSave(Guid classroomId, string kind, Guid activityId, Guid studentId, decimal? score,
        Guid? yearId, int? term, Guid? subjectId, string avgMode = "simple")
    {
        if (!IsStaffView()) return Forbid();
        // TASK 02: سیاست مشترک دسترسی — معلم فقط فعالیت‌های کلاس/درس خود را مدیریت کند
        if (!await access.CanAccessClassroomAsync(ActiveRole, UserId, classroomId)) return Forbid();
        var studentInClass = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(s => s.Id == studentId && s.ClassroomId == classroomId && s.Status == StudentStatus.Active && !s.IsDeleted);
        if (!studentInClass)
        {
            TempData["Error"] = "دانش‌آموز در کلاس انتخاب‌شده فعال نیست؛ نمره ثبت نشد.";
            return GradebookRedirect(classroomId, yearId, term, subjectId, avgMode);
        }

        if (kind == "exam")
        {
            var exam = await db.Exams.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == activityId && !e.IsDeleted);
            if (exam is null) return NotFound();
            if (exam.ClassroomId != classroomId || !await access.CanManageExamAsync(ActiveRole, UserId, exam)) return Forbid();
            // TASK 05: محدودهٔ معتبر نمره
            if (score is decimal ev && (ev < 0 || ev > exam.MaxScore))
            {
                TempData["Error"] = $"نمره باید بین ۰ و نمره کامل ({exam.MaxScore}) باشد.";
                return GradebookRedirect(classroomId, yearId, term, subjectId, avgMode);
            }
            var scoreRow = await db.Scores.IgnoreQueryFilters()
                .FirstOrDefaultAsync(sc => sc.ExamId == activityId && sc.StudentId == studentId && !sc.IsDeleted);
            if (scoreRow is null && score is not null)
            {
                db.Scores.Add(new Score { SchoolId = exam.SchoolId, ExamId = activityId, StudentId = studentId, ScoreValue = score.Value, RecordedByUserId = UserId });
            }
            else if (scoreRow is not null)
            {
                scoreRow.ScoreValue = score ?? 0m;
                scoreRow.RecordedByUserId = UserId;
            }
            if (score is not null && exam.Status == ExamStatus.Draft) exam.Status = ExamStatus.ScoreReady;
        }
        else
        {
            var hw = await db.Homeworks.IgnoreQueryFilters().FirstOrDefaultAsync(h => h.Id == activityId && !h.IsDeleted);
            if (hw is null) return NotFound();
            if (!hw.ClassroomIdsCsv.Contains(classroomId.ToString()) || !await access.CanManageHomeworkAsync(ActiveRole, UserId, hw)) return Forbid();
            if (score is decimal hv && (hv < 0 || hv > hw.MaxScore))
            {
                TempData["Error"] = $"نمره باید بین ۰ و نمره کامل ({hw.MaxScore}) باشد.";
                return GradebookRedirect(classroomId, yearId, term, subjectId, avgMode);
            }
            var sub = await db.HomeworkSubmissions.IgnoreQueryFilters()
                .FirstOrDefaultAsync(s => s.HomeworkId == activityId && s.StudentId == studentId && !s.IsDeleted);
            if (sub is not null) sub.Score = score;
        }
        await db.SaveChangesAsync();
        await auditService.LogAsync(kind == "exam" ? nameof(Score) : nameof(HomeworkSubmission), activityId.ToString(), AuditAction.Update,
            summaryFa: $"ثبت/به‌روزرسانی نمرهٔ {kind} در دفتر نمرات.", schoolId: SchoolId);
        TempData["Success"] = "نمره ثبت شد.";
        return GradebookRedirect(classroomId, yearId, term, subjectId, avgMode);
    }

    /// <summary>OR-05 TASK A01/A02: بازگشت به دفتر نمرات با حفظ فیلترهای سال/نوبت/درس/نوع میانگین.</summary>
    private IActionResult GradebookRedirect(Guid classroomId, Guid? yearId, int? term, Guid? subjectId, string? avgMode) =>
        RedirectToAction(nameof(Gradebook), new
        {
            id = classroomId,
            yearId,
            term,
            subjectId,
            avgMode = avgMode == "weighted" ? "weighted" : "simple",
        });

    /// <summary>ذخیرهٔ وزن‌دهی دفتر نمرات (درصد از ۱۰۰).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> WeightSave(Guid classroomId, int homeworkWeight, int examWeight, int participationWeight, int continuousWeight,
        Guid? yearId, int? term, Guid? subjectId, string avgMode = "simple")
    {
        if (!IsStaffView()) return Forbid();
        // OR-05 TASK A03: وزن‌دهی کلاسی بر همهٔ دروس اثر دارد؛ معلم فقط می‌تواند نمرات درس خود را مدیریت کند،
        // نه وزن‌دهی کل کلاس. این تنظیم متعلق به مدیر/کادر آموزشی است.
        var (isTeacherScopedW, _) = await access.GetTeacherScopeAsync(ActiveRole, UserId);
        if (isTeacherScopedW)
        {
            TempData["Error"] = "تغییر وزن‌دهی دفتر نمرات فقط برای مدیر و کادر آموزشی مجاز است.";
            return GradebookRedirect(classroomId, yearId, term, subjectId, avgMode);
        }
        // TASK 02: مدیریت وزن‌دهی فقط برای کلاس‌های تحت تدریس معلم
        if (!await access.CanAccessClassroomAsync(ActiveRole, UserId, classroomId)) return Forbid();
        var config = await db.GradebookConfigs.IgnoreQueryFilters()
            .FirstOrDefaultAsync(g => g.ClassroomId == classroomId && !g.IsDeleted);
        if (config is null)
        {
            config = new GradebookConfig { SchoolId = SchoolId!.Value, ClassroomId = classroomId };
            db.GradebookConfigs.Add(config);
        }
        config.HomeworkWeight = Math.Clamp(homeworkWeight, 0, 100);
        config.ExamWeight = Math.Clamp(examWeight, 0, 100);
        config.ParticipationWeight = Math.Clamp(participationWeight, 0, 100);
        config.ContinuousWeight = Math.Clamp(continuousWeight, 0, 100);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(GradebookConfig), classroomId.ToString(), AuditAction.Update,
            summaryFa: "وزن‌دهی دفتر نمرات به‌روزرسانی شد.");
        TempData["Success"] = "وزن‌دهی ذخیره شد.";
        return GradebookRedirect(classroomId, yearId, term, subjectId, avgMode);
    }

    /// <summary>
    /// خروجی Excel دفتر نمرات (OR-04 TASK 07) — از موتور ExcelExporter موجود (ClosedXML).
    /// ستون‌ها: دانش‌آموز + هر فعالیت (نمرهٔ خام و درصد نرمال‌شده) + میانگین وزنی/ساده.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GradebookExport(Guid id, Guid? yearId, int? term, Guid? subjectId, string avgMode = "simple")
    {
        if (!IsStaffView()) return Forbid();
        var classroomId = id;
        var classroom = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == classroomId && !c.IsDeleted);
        if (classroom is null) return NotFound();
        if (!await access.CanAccessClassroomAsync(ActiveRole, UserId, classroomId)) return Forbid();

        var displayYearId = yearId ?? await SchoolYar.Web.Services.AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, SchoolId!.Value, db);
        // OR-05 TASK A03: خروجی Excel نیز صرفاً اطلاعات مجاز همان معلم را شامل شود.
        var (isTeacherScopedE, teacherStaffIdE) = await access.GetTeacherScopeAsync(ActiveRole, UserId);
        List<Guid> allowedSubjectIdsE = [];
        List<string> allowedSubjectNamesE = [];
        if (isTeacherScopedE && teacherStaffIdE is Guid tidE)
        {
            var taughtMapE = await access.TaughtSubjectsByClassroomAsync(tidE);
            allowedSubjectIdsE = taughtMapE.GetValueOrDefault(classroomId, []);
            allowedSubjectNamesE = await db.Subjects.IgnoreQueryFilters().AsNoTracking()
                .Where(s => allowedSubjectIdsE.Contains(s.Id) && !s.IsDeleted)
                .Select(s => s.Name).ToListAsync();
        }
        var examQuery = db.Exams.IgnoreQueryFilters().AsNoTracking().Where(e => e.ClassroomId == classroomId && !e.IsDeleted);
        if (displayYearId is Guid dy) examQuery = examQuery.Where(e => e.AcademicYearId == dy);
        if (term is int t && t > 0)
            examQuery = t switch
            {
                1 => examQuery.Where(e => e.Type == ExamType.Midterm),
                2 => examQuery.Where(e => e.Type == ExamType.Final),
                3 => examQuery.Where(e => e.Type != ExamType.Midterm && e.Type != ExamType.Final),
                _ => examQuery,
            };
        if (subjectId is Guid sidF) examQuery = examQuery.Where(e => e.SubjectId == sidF);
        var examColumns = await examQuery.OrderBy(e => e.Date)
            .Select(e => new ActivityColumn { Id = e.Id, Kind = "exam", Label = e.Title + " (" + e.Subject + ")", MaxScore = e.MaxScore, SubjectId = e.SubjectId, SubjectName = e.Subject }).ToListAsync();
        var classroomStr = classroomId.ToString();
        var hwQuery = db.Homeworks.IgnoreQueryFilters().AsNoTracking()
            .Where(h => !h.IsDeleted && h.Status != HomeworkStatus.Draft && h.ClassroomIdsCsv.Contains(classroomStr));
        if (subjectId is Guid sidH) hwQuery = hwQuery.Where(h => h.SubjectId == sidH);
        var hwList = await hwQuery.OrderBy(h => h.DueAtUtc)
            .Select(h => new ActivityColumn { Id = h.Id, Kind = "homework", Label = h.Title, MaxScore = h.MaxScore, SubjectId = h.SubjectId, SubjectName = h.Subject!.Name }).ToListAsync();
        var columns = ApplyTeacherSubjectScope(examColumns, hwList, isTeacherScopedE, allowedSubjectIdsE, allowedSubjectNamesE);

        var students = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.ClassroomId == classroomId && s.Status == StudentStatus.Active && !s.IsDeleted)
            .OrderBy(s => s.FileNumber)
            .Select(s => new GradebookStudentRow { Id = s.Id, Name = s.FirstName + " " + s.LastName, FileNumber = s.FileNumber })
            .ToListAsync();
        var examIds = columns.Where(c => c.Kind == "exam").Select(c => c.Id).ToList();
        var hwIds = columns.Where(c => c.Kind == "homework").Select(c => c.Id).ToList();
        var studentIds = students.Select(s => s.Id).ToList();
        var examScores = await db.Scores.IgnoreQueryFilters().AsNoTracking()
            .Where(sc => examIds.Contains(sc.ExamId) && studentIds.Contains(sc.StudentId) && !sc.IsDeleted)
            .Select(sc => new { sc.ExamId, sc.StudentId, sc.ScoreValue }).ToListAsync();
        var hwScores = await db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => hwIds.Contains(s.HomeworkId) && studentIds.Contains(s.StudentId) && !s.IsDeleted && s.Score != null)
            .Select(s => new { s.HomeworkId, s.StudentId, Score = s.Score!.Value }).ToListAsync();
        foreach (var st in students)
            foreach (var col in columns)
                st.Scores[col.Id] = col.Kind == "exam"
                    ? examScores.FirstOrDefault(x => x.ExamId == col.Id && x.StudentId == st.Id)?.ScoreValue
                    : hwScores.FirstOrDefault(x => x.HomeworkId == col.Id && x.StudentId == st.Id)?.Score;

        var config = await db.GradebookConfigs.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(g => g.ClassroomId == classroomId && !g.IsDeleted);
        var hwW = config?.HomeworkWeight ?? 30; var exW = config?.ExamWeight ?? 50;
        var wSum = hwW + exW;

        // ستون‌ها: دانش‌آموز + هر فعالیت (خام و درصد) + میانگین
        var cols = new List<ExcelColumn> { new("شماره پرونده", r => ((GradebookStudentRow)r).FileNumber), new("دانش‌آموز", r => ((GradebookStudentRow)r).Name) };
        foreach (var col in columns)
        {
            var c = col;
            cols.Add(new ExcelColumn(c.Label + " (خام)", r =>
            {
                var v = ((GradebookStudentRow)r).Scores.TryGetValue(c.Id, out var sv) ? sv : (decimal?)null;
                return v?.ToString("0.##");
            }));
            cols.Add(new ExcelColumn(c.Label + " (درصد)", r =>
            {
                var v = ((GradebookStudentRow)r).Scores.TryGetValue(c.Id, out var sv) ? sv : (decimal?)null;
                return v is null ? null : GradingRules.Percentage(v.Value, c.MaxScore).ToString("0.#");
            }));
        }
        cols.Add(new ExcelColumn(avgMode == "weighted" ? "میانگین وزنی (از ۲۰)" : "میانگین (از ۲۰)", r =>
        {
            var st = (GradebookStudentRow)r;
            var scored = columns.Where(c => st.Scores.TryGetValue(c.Id, out var sv) && sv is not null).ToList();
            if (scored.Count == 0) return null;
            if (avgMode == "weighted" && wSum > 0)
            {
                decimal acc = 0m;
                foreach (var c in scored)
                {
                    var pct = st.Scores[c.Id]!.Value * 20m / (c.MaxScore <= 0 ? 20m : c.MaxScore);
                    var w = c.Kind == "exam" ? (decimal)exW : (decimal)hwW;
                    acc += pct * w;
                }
                return Math.Round(acc / wSum, 1).ToString("0.#");
            }
            return Math.Round(scored.Average(c => st.Scores[c.Id]!.Value * 20m / (c.MaxScore <= 0 ? 20m : c.MaxScore)), 1).ToString("0.#");
        }));

        var bytes = ExcelExporter.Export(students.Cast<object>(), cols, "دفتر نمرات");
        await auditService.LogAsync(nameof(Classroom), classroomId.ToString(), AuditAction.Update,
            summaryFa: $"خروجی Excel دفتر نمرات کلاس «{classroom.Name}» تولید شد.");
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"gradebook-{classroom.Name}-{DateTime.UtcNow:yyyyMMdd-HHmm}.xlsx".Replace(" ", "-"));
    }

    // ===================== جلسات والد–معلم =====================

    /// <summary>فهرست درخواست‌های جلسهٔ والدین برای پاسخ/پیگیری معلم.</summary>
    [HttpGet]
    public async Task<IActionResult> Meetings()
    {
        if (!IsStaffView()) return Forbid();
        var staff = await MyStaffAsync();
        // OR-07.2.1 TASK 02: کادر غیرمعلم (مثل schooladmin که StaffMember نیست) به میز کار مرکز جلسات هدایت شود
        // (قبلاً staff==null باعث فیلتر «جلسات بدون معلم» می‌شد و صفحه خالی «درخواستی ثبت نشده» نشان می‌داد).
        if (staff is null && ActiveRole != AppRoles.Teacher)
            return RedirectToAction("Index", "MeetingsAdmin");
        Guid? staffIdFilter = staff?.Id;
        var rawMeetings = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(m => !m.IsDeleted && (staffIdFilter == null || m.TeacherStaffId == null || m.TeacherStaffId == staffIdFilter))
            .OrderByDescending(m => m.RequestedAtUtc)
            .Include(m => m.Student).Include(m => m.Guardian).Include(m => m.Subject)
            .Take(50).ToListAsync();
        // تصویر در حافظه (کوچک) — اجازهٔ الگوهای is و فراخوانی کمکی
        var meetings = rawMeetings.Select(m => new MeetingRow
        {
            Id = m.Id,
            StudentName = m.Student!.FirstName + " " + m.Student.LastName,
            GuardianName = m.Guardian!.FirstName + " " + m.Guardian.LastName,
            SubjectName = m.Subject != null ? m.Subject.Name : null,
            Status = m.Status, StatusFa = ParentMeetingRequest.ToFa(m.Status), Badge = ParentMeetingRequest.BadgeClass(m.Status),
            RequestedAtJalali = PersianDateHelper.ToJalaliDateTimeString(m.RequestedAtUtc),
            ProposedSlots = m.ProposedSlotsFaCsv,
            TeacherSlots = m.TeacherProposedSlotsFaCsv,
            ParentNote = m.ParentNote, ResponseNote = m.ResponseNote,
            ScheduledStartJalali = m.ScheduledStartUtc is DateTime s ? PersianDateHelper.ToJalaliDateTimeString(s) : null,
            CompletenessFa = ParentMeetingCompletenessRules.ToFa(ParentMeetingCompletenessRules.Classify(m, DateTime.UtcNow)),
            CompletenessBadge = ParentMeetingCompletenessRules.BadgeClass(ParentMeetingCompletenessRules.Classify(m, DateTime.UtcNow)),
        }).ToList();
        ViewData["Meetings"] = meetings;
        return View();
    }

    /// <summary>
    /// OR-07.2.1 TASK 01: پاسخ معلم به درخواست جلسه: بررسی/پذیرش/پیشنهاد زمان/رد/لغو + زمان پیشنهادی.
    /// همهٔ انتقال وضعیت از سرویس مرکزی IParentMeetingWorkflowService عبور می‌کنند.
    /// «انجام شد» دیگر از این مسیر پذیرفته نمی‌شود — خاتمه فقط از طریق فرم ثبت برگزاری (MeetingResult) و پس از سپری‌شدن زمان جلسه.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MeetingRespond(Guid id, string action, string? note, string? teacherSlotsFa)
    {
        if (!IsStaffView()) return Forbid();
        var meeting = await db.ParentMeetingRequests.IgnoreQueryFilters().Include(m => m.Student)
            .FirstOrDefaultAsync(m => m.Id == id && !m.IsDeleted);
        if (meeting is null) return NotFound();
        // OR-07.1 TASK 05: معلم صرفاً به جلسات مرتبط با مسئولیت خود دسترسی دارد (مدیر/کادر همه)
        var staff = await MyStaffAsync();
        var isTeacherOnly = ActiveRole == AppRoles.Teacher;
        if (isTeacherOnly && staff is not null && meeting.TeacherStaffId is Guid own && own != staff.Id)
            return Forbid();

        // OR-07.2.1 TASK 01: خاتمه فقط از مسیر فرم ثبت برگزاری (MeetingResult) و نه از این action
        if (action == "complete")
        {
            TempData["Error"] = "خاتمهٔ جلسه فقط از طریق فرم ثبت برگزاری (صورت‌جلسه و حضور) و پس از سپری‌شدن زمان جلسه مجاز است؛ از دکمهٔ «ارسال به فرم برگزاری» استفاده کنید.";
            return RedirectToAction(nameof(Meetings));
        }

        // OR-07.2.1: ماشین حالت واحد — هر اقدام باید گذار مجاز باشد
        ParentMeetingStatus target;
        switch (action)
        {
            case "review": target = ParentMeetingStatus.UnderReview; break;
            case "accept": target = ParentMeetingStatus.Accepted; break;
            case "propose": target = ParentMeetingStatus.TimeProposed; break;   // پیشنهاد زمان جایگزین
            case "reschedule": target = ParentMeetingStatus.Rescheduled; break; // سازگاری با فرم قدیم
            case "reject": target = ParentMeetingStatus.Rejected; break;
            case "cancel": target = ParentMeetingStatus.Cancelled; break;
            default:
                TempData["Error"] = "اقدام نامعتبر است.";
                return RedirectToAction(nameof(Meetings));
        }
        if (!ParentMeetingWorkflow.CanTransition(meeting.Status, target))
        {
            TempData["Error"] = $"این وضعیت ({ParentMeetingRequest.ToFa(meeting.Status)}) اجازهٔ اقدام «{action}» را نمی‌دهد.";
            return RedirectToAction(nameof(Meetings));
        }

        if (action == "accept")
        {
            // زمان‌بندی با اولین زمان پیشنهادی معلم یا والد (با زیرساخت تاریخ مشترک)
            var acceptedSlot = FirstSlot(teacherSlotsFa) ?? FirstSlot(meeting.TeacherProposedSlotsFaCsv) ?? FirstSlot(meeting.ProposedSlotsFaCsv);
            if (acceptedSlot is DateTime slotUtc)
            {
                // OR-07.2.3 TASK 01: پذیرش زمان منقضی‌شده (گذشته) مجاز نیست — اعتبارسنجی سمت سرور
                var slotPastErr = ParentMeetingTimingRules.ValidateAcceptableSlotFa(slotUtc, DateTime.UtcNow);
                if (slotPastErr is not null)
                {
                    TempData["Error"] = slotPastErr;
                    return RedirectToAction(nameof(Meetings));
                }
                // OR-07.1 TASK 02: کنترل تداخل با سایر جلسات معلم/دانش‌آموز و برنامهٔ تدریس معلم
                var conflictError = await MeetingConflictAsync(meeting, slotUtc, slotUtc.AddHours(1));
                if (conflictError is not null)
                {
                    TempData["Error"] = conflictError;
                    return RedirectToAction(nameof(Meetings));
                }
                meeting.ScheduledStartUtc = slotUtc;
                meeting.ScheduledEndUtc = slotUtc.AddHours(1);
            }
            else
            {
                TempData["Error"] = "زمان معتبری برای جلسه یافت نشد؛ لطفاً «زمان پیشنهادی معلم» را با قالب شمسی مانند 1405/10/12 14:30 وارد کنید.";
                return RedirectToAction(nameof(Meetings));
            }
        }
        else if (action is "propose" or "reschedule")
        {
            // OR-07.1 TASK 03: پیشنهاد زمان جایگزین معلم — الزام زمان معتبر (شمسی)
            if (string.IsNullOrWhiteSpace(teacherSlotsFa) || FirstSlot(teacherSlotsFa) is null)
            {
                TempData["Error"] = "برای پیشنهاد زمان جایگزین، تاریخ و ساعت شمسی معتبر (مثل 1405/10/12 14:30) وارد کنید.";
                return RedirectToAction(nameof(Meetings));
            }
            // OR-07.2.3 TASK 01: پیشنهاد زمان جایگزینِ گذشته مجاز نیست
            var proposePastErr = ParentMeetingTimingRules.ValidateProposedSlotsFa(teacherSlotsFa, DateTime.UtcNow);
            if (proposePastErr is not null)
            {
                TempData["Error"] = proposePastErr;
                return RedirectToAction(nameof(Meetings));
            }
            meeting.TeacherProposedSlotsFaCsv = teacherSlotsFa.Trim();
        }

        // OR-07.2.1 TASK 01: اعمال تغییر وضعیت از طریق سرویس مرکزی (ماشین حالت + زمان‌بندی + Audit + تقویم)
        var (ok, errorFa) = await meetingWorkflow.ChangeStatusAsync(meeting, target, DateTime.UtcNow,
            noteFa: note, reasonFa: action == "cancel" ? note : null);
        if (!ok)
        {
            TempData["Error"] = errorFa;
            return RedirectToAction(nameof(Meetings));
        }
        meeting.RespondedByUserId = UserId;
        if (staff is not null) meeting.TeacherStaffId ??= staff.Id;
        await db.SaveChangesAsync();
        TempData["Success"] = "وضعیت درخواست جلسه به‌روزرسانی شد.";
        return RedirectToAction(nameof(Meetings));
    }

    /// <summary>
    /// OR-07.1 TASK 03: ثبت نتیجه جلسه (صورتجلسه، حضور، اقدام پیگیری، مسئول، مهلت، خلاصه قابل انتشار و یادداشت داخلی) و خاتمهٔ جلسه.
    /// فقط برای معلم مربوط به جلسه یا کادر مجاز؛ وضعیت جلسه باید Accepted باشد (ماشین حالت).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MeetingResult(Guid id, Guid? followUpOwnerStaffId, string? followUpDueJalali,
        string? followUpDueTime, ParentMeetingAttendance attendance = ParentMeetingAttendance.NotRecorded,
        ParentMeetingAttendance teacherAttendance = ParentMeetingAttendance.NotRecorded,
        ParentMeetingAttendance parentAttendance = ParentMeetingAttendance.NotRecorded,
        ParentMeetingAttendance studentAttendance = ParentMeetingAttendance.NotRecorded,
        string? actualStartJalali = null, string? actualStartTime = null,
        string? actualEndJalali = null, string? actualEndTime = null,
        string? titleFa = null, string? reason = null,
        string? minutesTopicsFa = null, string? minutesIssuesFa = null,
        string? minutesDecisionsFa = null, string? minutesSuggestionsFa = null,
        string? minutesAgreementsFa = null, string? outcomeFa = null, string? followUpActionsFa = null,
        string? sharedSummaryFa = null, string? internalNoteFa = null, string? revisionReasonFa = null)
    {
        if (!IsStaffView()) return Forbid();
        var meeting = await db.ParentMeetingRequests.IgnoreQueryFilters().Include(m => m.Student)
            .FirstOrDefaultAsync(m => m.Id == id && !m.IsDeleted);
        if (meeting is null) return NotFound();
        var staff = await MyStaffAsync();
        var isTeacherOnly = ActiveRole == AppRoles.Teacher;
        if (isTeacherOnly && staff is not null && meeting.TeacherStaffId is Guid own && own != staff.Id)
            return Forbid();

        var now = DateTime.UtcNow;
        // OR-07.2.1 TASK 01: خاتمهٔ جلسهٔ آینده / بی‌زمان سمت سرور رد می‌شود
        if (!ParentMeetingWorkflow.CanTransition(meeting.Status, ParentMeetingStatus.Completed))
        {
            TempData["Error"] = $"در وضعیت فعلی ({ParentMeetingRequest.ToFa(meeting.Status)}) ثبت نتیجه/خاتمه ممکن نیست؛ ابتدا زمان جلسه باید تأیید شود.";
            return RedirectToAction(nameof(Meetings));
        }
        var isRevision = meeting.Status == ParentMeetingStatus.Completed;
        if (!isRevision && !ParentMeetingTimingRules.CanMarkCompleted(meeting, now))
        {
            TempData["Error"] = ParentMeetingTimingRules.CompletionBlockReasonFa(meeting, now);
            return RedirectToAction(nameof(Meetings));
        }

        // OR-07.2.1 TASK 01/03: اطلاعات ضروری خاتمه (صورتجلسه/نتیجه و حضور) — بدون آن‌ها خاتمه مجاز نیست
        var hasOutcome = !string.IsNullOrWhiteSpace(outcomeFa) || !string.IsNullOrWhiteSpace(minutesDecisionsFa)
                         || !string.IsNullOrWhiteSpace(minutesTopicsFa) || !string.IsNullOrWhiteSpace(meeting.OutcomeFa);
        var hasAttendance = attendance != ParentMeetingAttendance.NotRecorded || teacherAttendance != ParentMeetingAttendance.NotRecorded
                            || parentAttendance != ParentMeetingAttendance.NotRecorded || meeting.Attendance != ParentMeetingAttendance.NotRecorded;
        if (!hasOutcome)
        {
            TempData["Error"] = "برای خاتمهٔ جلسه، ثبت «نتیجه و مصوبات» یا «موضوعات مطرح‌شده» ضروری است.";
            return RedirectToAction(nameof(Meetings));
        }
        if (!hasAttendance)
        {
            TempData["Error"] = "برای خاتمهٔ جلسه، ثبت وضعیت حضور (حداقل حضور کلی جلسه) ضروری است.";
            return RedirectToAction(nameof(Meetings));
        }

        // زمان واقعی شروع/پایان: اختیاری اما در صورت ورود باید معتبر باشد؛ پیش‌فرض = زمان‌بندی‌شدهٔ جلسه
        DateTime? actualStartUtc = meeting.ScheduledStartUtc, actualEndUtc = meeting.ScheduledEndUtc;
        if (!string.IsNullOrWhiteSpace(actualStartJalali) || !string.IsNullOrWhiteSpace(actualStartTime))
        {
            if (!PersianDateHelper.TryJalaliDateTimeToUtc(actualStartJalali, actualStartTime, out var ast))
            { TempData["Error"] = "زمان واقعی شروع معتبر نیست؛ قالب شمسی مثل 1405/10/19 و ساعت 17:05."; return RedirectToAction(nameof(Meetings)); }
            actualStartUtc = ast;
        }
        if (!string.IsNullOrWhiteSpace(actualEndJalali) || !string.IsNullOrWhiteSpace(actualEndTime))
        {
            if (!PersianDateHelper.TryJalaliDateTimeToUtc(actualEndJalali, actualEndTime, out var aet))
            { TempData["Error"] = "زمان واقعی پایان معتبر نیست؛ قالب شمسی مثل 1405/10/19 و ساعت 17:45."; return RedirectToAction(nameof(Meetings)); }
            actualEndUtc = aet;
        }
        if (actualStartUtc is DateTime asx && actualEndUtc is DateTime aex && aex < asx)
        { TempData["Error"] = "زمان واقعی پایان نمی‌تواند قبل از زمان واقعی شروع باشد."; return RedirectToAction(nameof(Meetings)); }

        DateTime? followUpDueUtc = meeting.FollowUpDueUtc;
        if (!string.IsNullOrWhiteSpace(followUpDueJalali))
        {
            if (!PersianDateHelper.TryJalaliDateTimeToUtc(followUpDueJalali, followUpDueTime, out var fdue))
            {
                TempData["Error"] = "مهلت پیگیری معتبر نیست؛ لطفاً تاریخ شمسی مثل 1405/10/15 و ساعت مثل 10:00 وارد کنید.";
                return RedirectToAction(nameof(Meetings));
            }
            followUpDueUtc = fdue;
        }
        // OR-07.2.1: اصلاح صورت‌جلسه فقط با ذکر دلیل (Audit + شمارندهٔ اصلاح‌ها)
        if (isRevision && string.IsNullOrWhiteSpace(revisionReasonFa))
        {
            TempData["Error"] = "این جلسه قبلاً خاتمه یافته است؛ برای اصلاح صورت‌جلسه باید دلیل اصلاح را ذکر کنید.";
            return RedirectToAction(nameof(Meetings));
        }

        // ثبت داده‌های زمان واقعی + حضور شرکت‌کنندگان + صورت‌جلسه ساخت‌یافته
        meeting.Attendance = attendance != ParentMeetingAttendance.NotRecorded ? attendance : meeting.Attendance;
        if (teacherAttendance != ParentMeetingAttendance.NotRecorded) meeting.TeacherAttendance = teacherAttendance;
        if (parentAttendance != ParentMeetingAttendance.NotRecorded) meeting.ParentAttendance = parentAttendance;
        if (studentAttendance != ParentMeetingAttendance.NotRecorded) meeting.StudentAttendance = studentAttendance;
        meeting.ActualStartUtc = actualStartUtc;
        meeting.ActualEndUtc = actualEndUtc;
        if (!string.IsNullOrWhiteSpace(titleFa)) meeting.TitleFa = titleFa.Trim();
        meeting.MinutesTopicsFa = string.IsNullOrWhiteSpace(minutesTopicsFa) ? meeting.MinutesTopicsFa : minutesTopicsFa.Trim();
        meeting.MinutesIssuesFa = string.IsNullOrWhiteSpace(minutesIssuesFa) ? meeting.MinutesIssuesFa : minutesIssuesFa.Trim();
        meeting.MinutesDecisionsFa = string.IsNullOrWhiteSpace(minutesDecisionsFa) ? meeting.MinutesDecisionsFa : minutesDecisionsFa.Trim();
        meeting.MinutesSuggestionsFa = string.IsNullOrWhiteSpace(minutesSuggestionsFa) ? meeting.MinutesSuggestionsFa : minutesSuggestionsFa.Trim();
        meeting.MinutesAgreementsFa = string.IsNullOrWhiteSpace(minutesAgreementsFa) ? meeting.MinutesAgreementsFa : minutesAgreementsFa.Trim();
        meeting.OutcomeFa = string.IsNullOrWhiteSpace(outcomeFa) ? meeting.OutcomeFa : outcomeFa.Trim();
        meeting.SharedSummaryFa = string.IsNullOrWhiteSpace(sharedSummaryFa) ? meeting.SharedSummaryFa : sharedSummaryFa.Trim();
        meeting.FollowUpActionsFa = string.IsNullOrWhiteSpace(followUpActionsFa) ? meeting.FollowUpActionsFa : followUpActionsFa.Trim();
        meeting.FollowUpOwnerStaffId = followUpOwnerStaffId ?? meeting.FollowUpOwnerStaffId;
        meeting.FollowUpDueUtc = followUpDueUtc;
        // یادداشت داخلی مدرسه (محرمانه — هرگز برای والد/دانش‌آموز نمایش داده نمی‌شود)
        meeting.InternalNoteFa = string.IsNullOrWhiteSpace(internalNoteFa) ? meeting.InternalNoteFa : internalNoteFa.Trim();
        meeting.MinutesRecordedByUserId = UserId;
        meeting.MinutesRecordedAtUtc = now;
        if (isRevision)
        {
            meeting.MinutesRevisionCount++;
            meeting.MinutesLastRevisionReasonFa = revisionReasonFa!.Trim();
        }
        meeting.RespondedByUserId = UserId;
        meeting.RespondedAtUtc = now;
        await db.SaveChangesAsync();

        if (!isRevision)
        {
            // OR-07.2.1 TASK 01: انتقال وضعیت از سرویس مرکزی (ماشین حالت + زمان‌بندی + Audit + تقویم)
            var (ok, errorFa) = await meetingWorkflow.ChangeStatusAsync(meeting, ParentMeetingStatus.Completed, now,
                noteFa: reason, reasonFa: revisionReasonFa);
            if (!ok)
            {
                TempData["Error"] = errorFa;
                return RedirectToAction(nameof(Meetings));
            }
        }
        else
        {
            // OR-07.2.1: اصلاح صورت‌جلسهٔ خاتمه‌یافته — Audit با دلیل (وضعیت تغییر نمی‌کند)
            await auditService.LogAsync(nameof(ParentMeetingRequest), meeting.Id.ToString(), AuditAction.Update,
                summaryFa: $"اصلاح صورت‌جلسه/نتیجهٔ جلسهٔ «{meeting.Student?.FirstName ?? "دانش‌آموز"}» (اصلاح #{meeting.MinutesRevisionCount}) — دلیل: {revisionReasonFa!.Trim()}.",
                schoolId: SchoolId);
            await meetingWorkflow.SyncCalendarAsync(meeting);
        }

        // پیام صادقانه: «نتیجه و پیگیری‌ها ثبت شد» فقط وقتی واقعاً نتیجه یا اقدام ثبت شده باشد
        var hasFollowUp = !string.IsNullOrWhiteSpace(meeting.FollowUpActionsFa) || meeting.FollowUpOwnerStaffId is not null || meeting.FollowUpDueUtc is not null;
        if (isRevision)
            TempData["Success"] = "صورت‌جلسه اصلاح شد (دلیل و شمارهٔ اصلاح در Audit ثبت شد).";
        else if (hasFollowUp)
            TempData["Success"] = "نتیجهٔ جلسه و پیگیری‌های آن ثبت شد و جلسه خاتمه یافت.";
        else
            TempData["Success"] = "نتیجهٔ جلسه ثبت و جلسه خاتمه یافت (اقدام پیگیری ثبت نشده است).";

        return RedirectToAction(nameof(MeetingComplete), new { id = meeting.Id });
    }

    /// <summary>
    /// OR-07.2.1 TASK 01/03: صفحهٔ فرم ثبت برگزاری/صورت‌جلسه (از دکمهٔ «انجام شد» به اینجا هدایت می‌شود).
    /// فقط برای جلسهٔ زمان‌سپری‌شده (یا اصلاح جلسهٔ خاتمه‌یافته با دلیل). برای جلسهٔ آینده دلیل مسدودبودن نشان داده می‌شود.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> MeetingComplete(Guid id)
    {
        if (!IsStaffView()) return Forbid();
        var meeting = await db.ParentMeetingRequests.IgnoreQueryFilters()
            .Include(m => m.Student).ThenInclude(s => s!.Classroom)
            .Include(m => m.Guardian).Include(m => m.TeacherStaff).Include(m => m.Subject)
            .Include(m => m.FollowUpOwnerStaff)
            .FirstOrDefaultAsync(m => m.Id == id && !m.IsDeleted);
        if (meeting is null) return NotFound();
        var staff = await MyStaffAsync();
        var isTeacherOnly = ActiveRole == AppRoles.Teacher;
        if (isTeacherOnly && staff is not null && meeting.TeacherStaffId is Guid own && own != staff.Id)
            return Forbid();

        var now = DateTime.UtcNow;
        var isRevision = meeting.Status == ParentMeetingStatus.Completed;
        var canComplete = isRevision || ParentMeetingTimingRules.CanMarkCompleted(meeting, now);
        ViewData["Meeting"] = meeting;
        ViewData["IsRevision"] = isRevision;
        ViewData["CanComplete"] = canComplete;
        ViewData["BlockReasonFa"] = canComplete ? null : ParentMeetingTimingRules.CompletionBlockReasonFa(meeting, now);
        ViewData["FollowUpOwnerOptions"] = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == meeting.SchoolId && !s.IsDeleted && s.IsActive)
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(s.FirstName + " " + s.LastName, s.Id.ToString())).ToListAsync();
        ViewData["Title"] = isRevision ? "اصلاح صورت‌جلسهٔ جلسه" : "ثبت برگزاری جلسه و صورت‌جلسه";
        return View();
    }

    /// <summary>
    /// OR-07.1 TASK 02: بررسی تداخل جلسه با سایر جلسات همان معلم/دانش‌آموز و با برنامهٔ تدریس معلم.
    /// خروجی: پیام فارسی در صورت تداخل، وگرنه null. جلسات لغو/تمام‌شده و همین جلسه استثنا هستند.
    /// </summary>
    private async Task<string?> MeetingConflictAsync(ParentMeetingRequest meeting, DateTime startUtc, DateTime endUtc)
    {
        var otherActiveStatuses = new[] { ParentMeetingStatus.Accepted, ParentMeetingStatus.UnderReview, ParentMeetingStatus.Rescheduled, ParentMeetingStatus.TimeProposed };
        if (meeting.TeacherStaffId is Guid tid)
        {
            var teacherConflict = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
                .Where(m => m.Id != meeting.Id && m.SchoolId == meeting.SchoolId && !m.IsDeleted
                            && m.TeacherStaffId == tid && otherActiveStatuses.Contains(m.Status)
                            && m.ScheduledStartUtc != null && m.ScheduledEndUtc != null
                            && m.ScheduledStartUtc < endUtc && startUtc < m.ScheduledEndUtc)
                .Select(m => new { m.Id, Start = m.ScheduledStartUtc!.Value })
                .FirstOrDefaultAsync();
            if (teacherConflict is not null)
                return $"تداخل: این معلم در این بازه جلسهٔ دیگری دارد ({PersianDateHelper.ToJalaliDateTimeString(teacherConflict.Start)}).";
        }
        var studentConflict = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.Id != meeting.Id && m.SchoolId == meeting.SchoolId && !m.IsDeleted
                        && m.StudentId == meeting.StudentId && otherActiveStatuses.Contains(m.Status)
                        && m.ScheduledStartUtc != null && m.ScheduledEndUtc != null
                        && m.ScheduledStartUtc < endUtc && startUtc < m.ScheduledEndUtc)
            .Select(m => new { m.Id, Start = m.ScheduledStartUtc!.Value })
            .FirstOrDefaultAsync();
        if (studentConflict is not null)
            return $"تداخل: برای این دانش‌آموز در این بازه جلسهٔ دیگری وجود دارد ({PersianDateHelper.ToJalaliDateTimeString(studentConflict.Start)}).";
        if (meeting.TeacherStaffId is Guid tid2)
        {
            var localStart = PersianDateHelper.UtcToLocal(startUtc);
            var engineDay = ((int)localStart.DayOfWeek + 1) % 7;
            var dayPattern = await bellSchedule.GetDayPatternAsync(meeting.SchoolId, null, engineDay, localStart.Date);
            var slots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.TeacherStaffId == tid2 && s.DayOfWeek == engineDay && !s.IsDeleted)
                .Select(s => s.PeriodIndex).ToListAsync();
            foreach (var p in slots)
            {
                var w = BellScheduleResolver.LessonWindow(dayPattern.Rows, p);
                if (w is null) continue;
                var lessonStart = PersianDateHelper.LocalToUtc(localStart.Date + w.Value.Start);
                var lessonEnd = PersianDateHelper.LocalToUtc(localStart.Date + w.Value.End);
                if (lessonStart < endUtc && startUtc < lessonEnd)
                    return $"تداخل: این زمان با زنگ تدریس معلم (زنگ {p}: {w.Value.Start:hh\\:mm}–{w.Value.End:hh\\:mm}) هم‌پوشانی دارد.";
            }
        }
        return null;
    }

    /// <summary>
    /// OR-07.1 TASK 02: اولین زمان پیشنهادی معتبر از CSV شمسی («1405/10/12 14:30» → UTC واقعی).
    /// از زیرساخت مشترک PersianDateHelper استفاده می‌کند — واردکردن تاریخ میلادی اشتباه نمی‌سازد.
    /// </summary>
    // OR-07.2.3 TASK 01: تک‌منبع مشترک — از PersianDateHelper.FirstSlotUtc (همان منطق یکسان در والد/معلم/مدیر)
    private static DateTime? FirstSlot(string? csv) => PersianDateHelper.FirstSlotUtc(csv);

    /// <summary>
    /// OR-07.1 TASK 02: همگام‌سازی رویداد تقویم جلسهٔ تأییدشده برای والد و معلم.
    /// از سرویس مشترک CalendarSyncService (کلید Dedupe = (Source=ParentMeeting, SourceId=meeting.Id)) استفاده می‌کند؛
    /// دو جلسهٔ متفاوت برای یک دانش‌آموز دو رویداد مستقل می‌سازند؛ تغییر ساعت همان رویداد را به‌روزرسانی می‌کند (بدون تکرار).
    /// </summary>
    private async Task UpsertMeetingCalendarEventAsync(ParentMeetingRequest meeting)
    {
        var studentName = meeting.Student is not null
            ? meeting.Student.FirstName + " " + meeting.Student.LastName
            : "دانش‌آموز";
        var title = $"جلسه والد–معلم: {studentName}";
        var active = meeting.Status is ParentMeetingStatus.Accepted or ParentMeetingStatus.Rescheduled
                     or ParentMeetingStatus.Completed or ParentMeetingStatus.UnderReview;
        await calendarSync.SyncParentMeetingAsync(meeting.SchoolId, meeting.Id, title,
            meeting.TeacherStaffId, meeting.StudentId, meeting.ScheduledStartUtc, meeting.ScheduledEndUtc,
            active: active && meeting.ScheduledStartUtc is not null);
    }

    public sealed class GradingRow
    {
        public Guid StudentId { get; set; }
        public string StudentName { get; set; } = string.Empty;
        public string FileNumber { get; set; } = string.Empty;
        public string PhotoUrl { get; set; } = string.Empty;
        public SubmissionStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public string? TextAnswer { get; set; }
        public DateTime? SubmittedAtUtc { get; set; }
        public bool IsLate { get; set; }
        public decimal? Score { get; set; }
        public string? Feedback { get; set; }
    }

    public sealed class GradebookStudentRow
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string FileNumber { get; set; } = string.Empty;
        public Dictionary<Guid, decimal?> Scores { get; } = new();
    }

    public sealed class ActivityColumn
    {
        public Guid Id { get; set; }
        public string Kind { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public decimal MaxScore { get; set; }
        /// <summary>نوع ارزشیابی آزمون (برای برچسب نوبت/ترم) — OR-04 TASK 07.</summary>
        public ExamType Type { get; set; } = ExamType.Continuous;
        /// <summary>شناسهٔ درس فعالیت (برای کنترل محدودهٔ مجاز معلم) — OR-05 TASK A03.</summary>
        public Guid? SubjectId { get; set; }
        /// <summary>نام درس (برای آزمون‌های قدیمی بدون SubjectId) — OR-05 TASK A03.</summary>
        public string? SubjectName { get; set; }
    }

    /// <summary>
    /// OR-05 TASK A03: اعمال محدودهٔ موضوعی معلم روی ستون‌های دفتر نمرات.
    /// معلم فقط آزمون/تکلیف دروس تدریس‌شده در همین کلاس را می‌بیند؛
    /// آزمون قدیمی (بدون SubjectId) با نام درس تطبیق می‌یابد. مدیر/کادر بدون محدودیت.
    /// </summary>
    private static List<ActivityColumn> ApplyTeacherSubjectScope(
        List<ActivityColumn> examColumns, List<ActivityColumn> hwColumns,
        bool isTeacherScoped, List<Guid> allowedSubjectIds, List<string> allowedSubjectNames)
    {
        var all = examColumns.Concat(hwColumns).ToList();
        if (!isTeacherScoped) return all;
        var idSet = allowedSubjectIds.ToHashSet();
        var nameSet = allowedSubjectNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return all.Where(c =>
            (c.SubjectId is Guid sid && idSet.Contains(sid)) ||
            (c.SubjectId is null && c.SubjectName is not null && nameSet.Contains(c.SubjectName))
        ).ToList();
    }

    public sealed class MeetingRow
    {
        public Guid Id { get; set; }
        public string StudentName { get; set; } = string.Empty;
        public string GuardianName { get; set; } = string.Empty;
        public string? SubjectName { get; set; }
        public ParentMeetingStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public string Badge { get; set; } = string.Empty;
        public string RequestedAtJalali { get; set; } = string.Empty;
        public string? ProposedSlots { get; set; }
        public string? TeacherSlots { get; set; }
        public string? ParentNote { get; set; }
        public string? ResponseNote { get; set; }
        public string? ScheduledStartJalali { get; set; }
        // OR-07.2.2 TASK 03: وضعیت یکپارچهٔ کامل بودن جلسه (سیاست واحد)
        public string CompletenessFa { get; set; } = string.Empty;
        public string CompletenessBadge { get; set; } = string.Empty;
    }

    public sealed class TodaySlot
    {
        public int Period { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string Classroom { get; set; } = string.Empty;
        public Guid ClassroomId { get; set; }
        /// <summary>ساعت شروع واقعی زنگ از ساعت‌بندی مدرسه (OR-06 TASK 03)؛ خالی = الگو تعریف نشده.</summary>
        public string StartFa { get; set; } = string.Empty;
        public string EndFa { get; set; } = string.Empty;
        /// <summary>وضعیت زنگ نسبت به زمان واقعی (OR-06 TASK 04).</summary>
        public string StatusFa { get; set; } = string.Empty;
        public string StatusClass { get; set; } = "status-info";
    }

    public sealed class AttendanceNeedRow
    {
        public string Classroom { get; set; } = string.Empty;
        public Guid ClassroomId { get; set; }
    }

    public sealed class MessageRow
    {
        public string Title { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public string? LinkUrl { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public sealed class ClassroomRow
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int GradeLevel { get; set; }
    }

    public sealed class SessionRow
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string StartJalali { get; set; } = string.Empty;
        public string StatusFa { get; set; } = string.Empty;
        public string Badge { get; set; } = string.Empty;
    }

    public sealed class RosterRow
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string FileNumber { get; set; } = string.Empty;
        public string PhotoUrl { get; set; } = string.Empty;
    }

    public sealed class ExamRow
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string DateJalali { get; set; } = string.Empty;
        public decimal MaxScore { get; set; }
        /// <summary>شناسهٔ درس برای کنترل محدودهٔ تدریس معلم — OR-06 TASK 01.</summary>
        public Guid? SubjectId { get; set; }
    }
}