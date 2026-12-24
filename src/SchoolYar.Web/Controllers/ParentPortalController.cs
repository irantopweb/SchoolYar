using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

/// <summary>پنل والدین: فرزندان متصل و تجمیع نمرات/حضور/مالی/برنامه هر فرزند.</summary>
[Authorize]
public class ParentPortalController(
    SchoolYarDbContext db,
    SchoolYar.Infrastructure.Services.IAcademicEvaluationService evaluation,
    SchoolYar.Web.Services.IBellScheduleService bellSchedule,
    SchoolYar.Infrastructure.Services.ICalendarSyncService calendarSync,
    SchoolYar.Infrastructure.Services.IAuditService auditService,
    SchoolYar.Infrastructure.Services.IPdfReportService pdfReport,
    SchoolYar.Infrastructure.Services.IFileStorage fileStorage) : Controller
{
    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private async Task<Guardian?> MyGuardianAsync()
    {
        var uid = UserId;
        return uid is null ? null : await db.Guardians.AsNoTracking().FirstOrDefaultAsync(g => g.UserId == uid);
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var guardian = await MyGuardianAsync();
        if (guardian is null) return View("NoProfile");
        var links = await db.StudentGuardians.AsNoTracking().Where(l => l.GuardianId == guardian.Id).ToListAsync();
        var ids = links.Select(l => l.StudentId).ToList();
        var students = await db.Students.AsNoTracking()
            .Where(s => ids.Contains(s.Id))
            .Select(s => new ParentChildRow
            {
                StudentId = s.Id,
                FullName = s.FirstName + " " + s.LastName,
                FileNumber = s.FileNumber,
                ClassName = s.Classroom == null ? null : s.Classroom.Name,
            })
            .ToListAsync();
        var rel = links.ToDictionary(l => l.StudentId, l => l.Relationship.ToString());
        foreach (var c in students) c.RelationshipFa = rel.TryGetValue(c.StudentId, out var r) ? r : "";

        // OR-07.2.2 TASK 01: شمارندهٔ اقدامات پیگیری والد (باز، معوق، نیازمند اصلاح، در انتظار تأیید) از داده واقعی
        var nowUtc = DateTime.UtcNow;
        var myFollowUps = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.OwnerKind == FollowUpOwnerKind.Parent && a.OwnerGuardianId == guardian.Id && !a.IsDeleted)
            .Select(a => new { a.Status, a.DueAtUtc }).ToListAsync();
        ViewData["FollowUpsOpen"] = myFollowUps.Count(a => a.Status is FollowUpActionStatus.Pending or FollowUpActionStatus.InProgress or FollowUpActionStatus.SubmittedForApproval or FollowUpActionStatus.NeedsRevision);
        ViewData["FollowUpsOverdue"] = myFollowUps.Count(a => a.DueAtUtc is DateTime d && d < nowUtc
            && (a.Status == FollowUpActionStatus.Pending || a.Status == FollowUpActionStatus.InProgress || a.Status == FollowUpActionStatus.NeedsRevision));
        ViewData["FollowUpsNeedsRevision"] = myFollowUps.Count(a => a.Status == FollowUpActionStatus.NeedsRevision);
        ViewData["FollowUpsAwaitingApproval"] = myFollowUps.Count(a => a.Status == FollowUpActionStatus.SubmittedForApproval);
        return View(students);
    }

    [HttpGet]
    public async Task<IActionResult> Child(Guid id)
    {
        var guardian = await MyGuardianAsync();
        if (guardian is null) return View("NoProfile");
        var allowed = await db.StudentGuardians.AsNoTracking().AnyAsync(l => l.GuardianId == guardian.Id && l.StudentId == id);
        if (!allowed) return NotFound();
        var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (student is null) return NotFound();

        var model = new ParentChildDetailViewModel
        {
            StudentId = id,
            FullName = student.FirstName + " " + student.LastName,
            FileNumber = student.FileNumber,
            ClassName = student.Classroom == null ? null : student.Classroom.Name,
        };

        // TASK 06: سال پیش‌فرض = سال انتخاب‌شده در سربرگ (کوکی، fallback سال جاری)؛ فقط نتایج منتشرشدهٔ آزمون؛
        // معدل فقط درون همان سال محاسبه می‌شود (ترکیب نمرات سال‌های مختلف ممنوع) و سوابق سال‌های قبل حفظ‌اند.
        // OR-04 TASK 06 باقی‌مانده: برچسب سال/نوبت هر نمره + عنوان سال برای پیام «نبود نمره در سال جاری».
        var displayYearId = await SchoolYar.Web.Services.AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, student.SchoolId, db);
        ViewData["DisplayYearTitle"] = displayYearId is Guid dyIdP
            ? await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().Where(y => y.Id == dyIdP).Select(y => y.Title).FirstOrDefaultAsync()
            : null;
        var grades = await (from sc in db.Scores.AsNoTracking()
                            join e in db.Exams.AsNoTracking() on sc.ExamId equals e.Id
                            where sc.StudentId == id && e.Status == ExamStatus.Published
                            where displayYearId == null || e.AcademicYearId == displayYearId
                            select new ParentGradeRow { Subject = e.Subject, ExamTitle = e.Title, Score = sc.ScoreValue, MaxScore = e.MaxScore, YearFa = e.AcademicYear!.Title, TermFa = PortalRules.TermFa(e.Type) }).ToListAsync();
        model.Grades = grades;
        // OR-05 TASK A04: معدل از سرویس مرکزی محاسبات آموزشی — قواعد یکسان با کارنامه وب/PDF و پنل دانش‌آموز؛
        // نبود نمرهٔ منتشرشده ≠ نمره صفر (معدل null → «محاسبه نشده» + علت)، نمرات پیش‌نویس وارد معدل رسمی نمی‌شوند،
        // نمرات سال‌های مختلف ترکیب نمی‌شوند و هر ارزشیابی فقط یک بار شمرده می‌شود.
        var evaluationResult = await evaluation.EvaluateAsync(id, student.SchoolId, displayYearId);
        model.AverageScore = evaluationResult.Gpa is double gv ? Math.Round((decimal)gv, 2) : null;
        model.WeightedAverageScore = evaluationResult.WeightedGpa is double wv ? Math.Round((decimal)wv, 2) : null;
        model.GpaReasonFa = evaluationResult.ReasonFa;

        var att = await db.AttendanceRecords.AsNoTracking().Where(a => a.StudentId == id)
            .GroupBy(a => a.Status.ToString()).Select(g => new { g.Key, C = g.Count() }).ToListAsync();
        model.PresentCount = att.Where(x => x.Key == "Present").Sum(x => x.C);
        model.LateCount = att.Where(x => x.Key == "Late").Sum(x => x.C);
        model.AbsentCount = att.Where(x => x.Key == "Absent").Sum(x => x.C);

        var inst = await db.Installments.AsNoTracking().Where(i => i.Invoice.StudentId == id)
            .GroupBy(i => i.Status.ToString()).Select(g => new { g.Key, C = g.Count() }).ToListAsync();
        model.UnpaidInstallments = inst.Where(x => x.Key != "Paid").Sum(x => x.C);

        if (student.ClassroomId is Guid cid)
        {
            model.Schedule = await db.ScheduleSlots.AsNoTracking()
                .Where(s => s.ClassroomId == cid)
                .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodIndex)
                .Select(s => new ParentScheduleRow { Day = s.DayOfWeek, Period = s.PeriodIndex, Subject = s.Subject.Name })
                .ToListAsync();

            // OR-06.1 TASK 02: ساعت واقعی و وضعیت زنگ از الگوی مؤثر مدرسه (همان منبع پنل معلم/دانش‌آموز)
            var todayLocal = PersianDateHelper.TodayInTimeZone();
            int engineDay = ((int)todayLocal.DayOfWeek + 1) % 7; // شنبه=۰ … جمعه=۶
            var dayPattern = await bellSchedule.GetDayPatternAsync(student.SchoolId, null, engineDay, todayLocal);
            var nowClock = PersianDateHelper.UtcToLocal(DateTime.UtcNow).TimeOfDay;
            static string HmP(TimeSpan t) => $"{t.Hours:00}:{t.Minutes:00}";
            foreach (var row in model.Schedule)
            {
                var w = BellScheduleResolver.LessonWindow(dayPattern.Rows, row.Period);
                row.StartFa = w is null ? "" : HmP(w.Value.Start);
                row.EndFa = w is null ? "" : HmP(w.Value.End);
                if (row.Day == engineDay)
                {
                    var st = BellScheduleTimingRules.LessonState(dayPattern.Rows, row.Period, nowClock,
                        isHoliday: dayPattern.IsHoliday);
                    row.StatusFa = LessonTimeStateFa.ToFa(st);
                    row.StatusClass = LessonTimeStateFa.BadgeClass(st);
                }
            }
            var dayWin = BellScheduleTimingRules.DayWindow(dayPattern.Rows);
            ViewData["DayWindowFa"] = dayWin is null ? null : $"{HmP(dayWin.Value.Start)} تا {HmP(dayWin.Value.End)}";
            ViewData["TodayEngineDay"] = engineDay;
            ViewData["IsHolidayToday"] = dayPattern.IsHoliday;
        }

        // ---------- Phase 3.1: تکالیف، رویدادها و اطلاعیه‌های فرزند ----------
        ViewData["Homework"] = await (from sub in db.HomeworkSubmissions.AsNoTracking()
                                      join hw in db.Homeworks.AsNoTracking() on sub.HomeworkId equals hw.Id
                                      where sub.StudentId == id && !hw.IsDeleted && hw.Status != HomeworkStatus.Draft && hw.Status != HomeworkStatus.Scheduled
                                      orderby hw.DueAtUtc
                                      select new HomeworkParentRow
                                      {
                                          Title = hw.Title, Subject = hw.Subject!.Name, DueAtUtc = hw.DueAtUtc,
                                          StatusFa = HomeworkRules.ToFa(sub.Status),
                                          Score = sub.Status == SubmissionStatus.PublishedResult ? sub.Score : null,
                                      }).Take(8).ToListAsync();

        var todayP = PersianDateHelper.TodayInTimeZone();
        var (evStart, evEnd) = (PersianDateHelper.JalaliToUtc(todayP), PersianDateHelper.JalaliToUtc(todayP.AddDays(14)));
        var evList = await db.SchoolCalendarEvents.AsNoTracking()
            .Where(e => e.SchoolId == student.SchoolId && !e.IsDeleted && e.Status == CalendarEventStatus.Planned
                        && e.StartUtc >= evStart && e.StartUtc <= evEnd)
            .OrderBy(e => e.StartUtc).ToListAsync();
        // OR-07.1 TASK 01: همان سیاست مشترک تقویم (CalendarRules.IsVisibleTo + CategoryVisibleForRole)
        // رویدادهای HomeworkDeadline حذف می‌شوند چون تکالیف در فهرست «Homework» همین صفحه جدا نمایش داده می‌شوند
        // (پیش‌تر رویداد مهلت تکلیف در Events هم می‌آمد و برای والد «تکراری» به‌نظر می‌رسید).
        evList = evList.Where(e => CalendarRules.IsVisibleTo(e, Domain.Security.AppRoles.Parent)
                                   && CalendarRules.CategoryVisibleForRole(e.Category, Domain.Security.AppRoles.Parent))
            .Take(6).ToList();
        ViewData["Events"] = evList.Select(e => new EventParentRow
        {
            Title = e.Title, StartUtc = e.StartUtc,
            CategoryFa = CalendarRules.ToFa(e.Category),
            Color = e.ColorHex ?? CalendarRules.DefaultColor(e.Category),
        }).ToList();

        if (guardian.UserId is Guid guardianUid)
        {
            ViewData["Announcements"] = await db.Messages.AsNoTracking()
                .Where(m => m.RecipientUserId == guardianUid)
                .OrderByDescending(m => m.CreatedAt).Take(5)
                .Select(m => new AnnouncementParentRow { Title = m.Title, Body = m.Body, CreatedAt = m.CreatedAt, LinkUrl = m.LinkUrl })
                .ToListAsync();
        }

        // ---------- Phase 3.2 §6: حضور امروز، روند تحصیلی، بازخوردها و جلسات ----------
        var todayAtt = await db.AttendanceRecords.AsNoTracking()
            .Where(a => a.StudentId == id && a.Date == PersianDateHelper.TodayInTimeZone().Date)
            .Select(a => a.Status.ToString()).FirstOrDefaultAsync();
        ViewData["TodayAttendance"] = todayAtt is null ? null : AttendanceRules.ToFa(Enum.Parse<AttendanceStatus>(todayAtt));

        // روند تحصیلی: درصد هر ارزشیابی به ترتیب تاریخ (برای نمودار کوچک)
        var trend = await (from sc in db.Scores.AsNoTracking()
                           join e in db.Exams.AsNoTracking() on sc.ExamId equals e.Id
                           where sc.StudentId == id && !e.IsDeleted && e.Status == ExamStatus.Published
                               && (displayYearId == null || e.AcademicYearId == displayYearId)
                           orderby e.Date
                           select new TrendPoint { Label = e.Title, Value = e.MaxScore > 0 ? (double)Math.Round(sc.ScoreValue * 100 / e.MaxScore, 1) : 0d })
                           .Take(10).ToListAsync();
        ViewData["Trend"] = trend;

        // بازخوردهای منتشرشدهٔ معلمان (نتایج تکالیف)
        ViewData["Feedback"] = await (from sub in db.HomeworkSubmissions.AsNoTracking()
                                      join hw in db.Homeworks.AsNoTracking() on sub.HomeworkId equals hw.Id
                                      where sub.StudentId == id && sub.Status == SubmissionStatus.PublishedResult && !hw.IsDeleted
                                      orderby sub.PublishedAtUtc descending
                                      select new FeedbackRow { HomeworkTitle = hw.Title, Score = sub.Score, MaxScore = hw.MaxScore, Feedback = sub.FeedbackPrivate })
                                      .Take(6).ToListAsync();

        // معلم/درسان قابل انتخاب برای درخواست جلسه + درخواست‌های من
        // رفع ایراد TASK07: معلمان بر اساس برنامهٔ واقعی کلاس فرزند؛ با نوع Concrete ذخیره می‌شود
        // (پیش‌تر لیست ناشناس ذخیره می‌شد و cast ویو به List<dynamic> شکست خورده → لیست خالی).
        List<MeetingTeacherRow> meetingTeachers = [];
        if (student.ClassroomId is Guid ccid)
        {
            var teacherRows = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.ClassroomId == ccid && s.TeacherStaffId != null && !s.IsDeleted)
                .Select(s => new { s.TeacherStaffId, Name = s.TeacherStaff!.FirstName + " " + s.TeacherStaff.LastName })
                .Distinct().ToListAsync();
            meetingTeachers = teacherRows.Select(x => new MeetingTeacherRow { TeacherStaffId = x.TeacherStaffId!.Value, Name = x.Name }).ToList();
        }
        ViewData["MeetingTeachers"] = meetingTeachers;
        ViewData["MyMeetings"] = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.StudentId == id && m.GuardianId == guardian.Id && !m.IsDeleted)
            .OrderByDescending(m => m.RequestedAtUtc).Take(8)
            .Select(m => new ParentMeetingSummaryRow
            {
                Id = m.Id, Status = m.Status,
                StatusFa = ParentMeetingRequest.ToFa(m.Status),
                Badge = ParentMeetingRequest.BadgeClass(m.Status),
                RequestedAtJalali = PersianDateHelper.ToJalaliDateTimeString(m.RequestedAtUtc),
                ScheduledStartJalali = m.ScheduledStartUtc.HasValue ? PersianDateHelper.ToJalaliDateTimeString(m.ScheduledStartUtc.Value) : null,
                ResponseNote = m.ResponseNote,
                // OR-07.1 TASK 03: نمای والد با اطلاعات قابل انتشار (نه یادداشت داخلی)
                ModeFa = ParentMeetingRequest.ModeFa(m.Mode),
                ReasonFa = m.ReasonFa,
                TeacherProposedSlotsFa = m.TeacherProposedSlotsFaCsv,
                ProposedSlotsFa = m.ProposedSlotsFaCsv,
                SharedSummaryFa = m.SharedSummaryFa,
                OutcomeFa = m.OutcomeFa,
                FollowUpActionsFa = m.FollowUpActionsFa,
                CancellationReasonFa = m.CancellationReasonFa,
                NextStepFa = ParentMeetingWorkflow.NextStepFa(m.Status),
                CanConfirmTime = (m.Status == ParentMeetingStatus.TimeProposed || m.Status == ParentMeetingStatus.Rescheduled)
                    && (m.TeacherProposedSlotsFaCsv != null || m.ProposedSlotsFaCsv != null),
                CanChangeOrCancel = ParentMeetingWorkflow.IsOpen(m.Status),
            }).ToListAsync();
        // رفع ایراد TASK07: دروس بر اساس برنامهٔ واقعی کلاس فرزند (نه همهٔ دروس مدرسه)، با نوع Concrete.
        List<MeetingSubjectRow> subjectOptions = [];
        if (student.ClassroomId is Guid subCid)
        {
            var subjectRows = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.ClassroomId == subCid && !s.IsDeleted)
                .Select(s => new { s.SubjectId, Name = s.Subject!.Name })
                .Distinct().ToListAsync();
            subjectOptions = subjectRows.Select(x => new MeetingSubjectRow { Id = x.SubjectId, Name = x.Name }).ToList();
        }
        ViewData["Subjects"] = subjectOptions;

        // OR-07.2.2 TASK 01: مصوبات (اقدامات پیگیری) مرتبط با جلسات این فرزند — برای نمایش در جزئیات پروندهٔ فرزند
        var studentFollowUpsForChild = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
            .Include(a => a.Meeting)
            .Where(a => a.Meeting!.StudentId == id && a.Meeting.SchoolId == student.SchoolId && !a.IsDeleted)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync();
        ViewData["StudentFollowUps"] = studentFollowUpsForChild;

        // OR-08.2 TASK 05: فقط توصیه‌های مشاوره‌ای که صریحاً برای همین والد منتشر شده‌اند (نه یادداشت محرمانه، نه توصیهٔ سایر مخاطبان).
        ViewData["CounselingRecommendations"] = await db.CounselingRecommendations.IgnoreQueryFilters().AsNoTracking()
            .Include(r => r.Case)
            .Where(r => r.SchoolId == student.SchoolId && !r.IsDeleted && !r.IsRevoked
                        && r.Audience == CounselingAudience.Parent
                        && (r.TargetGuardianId == guardian.Id || r.TargetGuardianId == null)
                        && r.Case!.StudentId == id && !r.Case.IsDeleted)
            .OrderByDescending(r => r.PublishedAtUtc)
            .ToListAsync();

        // OR-07.2.3 TASK 03: «گام بعدی» والد را بر اساس دادهٔ واقعی (اقدامات پیگیری و ناقص بودن صورت‌جلسه) بازنویسی کن
        if (ViewData["MyMeetings"] is List<ParentMeetingSummaryRow> mmRows)
        {
            var mmEntities = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.StudentId == id && x.GuardianId == guardian.Id && !x.IsDeleted)
                .OrderByDescending(x => x.RequestedAtUtc).Take(8).ToListAsync();
            var byId = mmEntities.ToDictionary(x => x.Id);
            foreach (var row in mmRows)
            {
                if (byId.TryGetValue(row.Id, out var ent))
                    row.NextStepFa = ParentMeetingWorkflow.NextStepFa(ent, DateTime.UtcNow, studentFollowUpsForChild);
            }
        }

        // ---------- Phase 6 §7: رویدادهای انضباطی/تشویقی — فقط مواردی که مدرسه صریحاً قابل مشاهدهٔ والدین علامت زده ----------
        var discRecords = await db.StudentDisciplineRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.StudentId == id && d.CanParentView && !d.IsDeleted)
            .OrderByDescending(d => d.Date)
            .Take(6)
            .ToListAsync();
        ViewData["Discipline"] = discRecords.Select(d => new DisciplineParentRow
        {
            TypeFa = StudentDisciplineRecord.ToFa(d.EventType),
            DateJalali = PersianDateHelper.ToJalaliString(d.Date),
            Title = d.Title,
            Description = d.Description,
        }).ToList();

        return View(model);
    }

    /// <summary>گزینهٔ معلم برای فرم درخواست جلسه (بر اساس برنامهٔ کلاس فرزند).</summary>
    public sealed class MeetingTeacherRow
    {
        public Guid TeacherStaffId { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>گزینهٔ درس برای فرم درخواست جلسه (بر اساس برنامهٔ کلاس فرزند).</summary>
    public sealed class MeetingSubjectRow
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    // ===================== درخواست جلسهٔ والد–معلم (Phase 3.2 §6) =====================

    /// <summary>والد درخواست جلسه ثبت می‌کند (با زمان‌های پیشنهادی و موضوع).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestMeeting(Guid studentId, string? slotsFa, string? note, Guid? subjectId, Guid? teacherStaffId,
        ParentMeetingMode mode = ParentMeetingMode.InPerson, string? reasonFa = null)
    {
        var guardian = await MyGuardianAsync();
        if (guardian is null) return View("NoProfile");
        var allowed = await db.StudentGuardians.AnyAsync(l => l.GuardianId == guardian.Id && l.StudentId == studentId);
        if (!allowed) return NotFound();
        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == studentId);
        if (student is null) return NotFound();

        // OR-07.2.3 TASK 01: درخواست عادی جلسه برای زمان گذشته مجاز نیست (اعتبارسنجی سمت سرور با زیرساخت مشترک شمسی/UTC).
        var slotPastErr = ParentMeetingTimingRules.ValidateProposedSlotsFa(slotsFa, DateTime.UtcNow);
        if (slotPastErr is not null)
        {
            TempData["Error"] = slotPastErr;
            return RedirectToAction(nameof(Child), new { id = studentId });
        }

        var entity = new ParentMeetingRequest
        {
            SchoolId = student.SchoolId,
            StudentId = studentId,
            GuardianId = guardian.Id,
            TeacherStaffId = teacherStaffId,
            SubjectId = subjectId,
            ProposedSlotsFaCsv = string.IsNullOrWhiteSpace(slotsFa) ? null : slotsFa.Trim(),
            ParentNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            ReasonFa = string.IsNullOrWhiteSpace(reasonFa) ? null : reasonFa.Trim(),
            Mode = mode,
            RequestedByStaff = false,
            RequestedByUserId = UserId,
            Status = ParentMeetingStatus.Requested,
        };
        db.ParentMeetingRequests.Add(entity);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(ParentMeetingRequest), entity.Id.ToString(), AuditAction.Create,
            summaryFa: $"درخواست جلسه توسط والد برای دانش‌آموز «{student.FirstName} {student.LastName}» ثبت شد (نوع: {ParentMeetingRequest.ModeFa(mode)}).",
            schoolId: student.SchoolId);
        TempData["Success"] = "درخواست جلسه ثبت شد؛ معلم آن را بررسی می‌کند.";
        return RedirectToAction(nameof(Child), new { id = studentId });
    }

    /// <summary>
    /// OR-07.1 TASK 03: تأیید زمان پیشنهادی توسط والد (TimeProposed/Rescheduled → Accepted)
    /// با ثبت زمان تأییدشده از پیشنهاد معلم و همگام‌سازی تقویم (کلید Meeting.Id).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmMeetingTime(Guid id, Guid studentId)
    {
        var guardian = await MyGuardianAsync();
        if (guardian is null) return View("NoProfile");
        var meeting = await db.ParentMeetingRequests.Include(m => m.Student).FirstOrDefaultAsync(m =>
            m.Id == id && m.GuardianId == guardian!.Id && !m.IsDeleted);
        if (meeting is null) return NotFound();
        if (!ParentMeetingWorkflow.CanTransition(meeting.Status, ParentMeetingStatus.Accepted))
        {
            TempData["Error"] = "در وضعیت فعلی امکان تأیید زمان وجود ندارد.";
            return RedirectToAction(nameof(Child), new { id = studentId });
        }
        var slot = FirstSlot(meeting.TeacherProposedSlotsFaCsv) ?? FirstSlot(meeting.ProposedSlotsFaCsv);
        if (slot is null)
        {
            TempData["Error"] = "زمان پیشنهادی معتبری برای تأیید یافت نشد؛ لطفاً از معلم بخواهید زمان پیشنهادی ثبت کند.";
            return RedirectToAction(nameof(Child), new { id = studentId });
        }
        // OR-07.2.3 TASK 01: تأیید زمان منقضی‌شده (گذشته) مجاز نیست.
        var expiredErr = ParentMeetingTimingRules.ValidateAcceptableSlotFa(slot.Value, DateTime.UtcNow);
        if (expiredErr is not null)
        {
            TempData["Error"] = expiredErr;
            return RedirectToAction(nameof(Child), new { id = studentId });
        }
        var before = meeting.Status;
        meeting.Status = ParentMeetingStatus.Accepted;
        meeting.ScheduledStartUtc = slot;
        meeting.ScheduledEndUtc = slot.Value.AddHours(1);
        meeting.RespondedByUserId = UserId;
        meeting.RespondedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await calendarSync.SyncParentMeetingAsync(meeting.SchoolId, meeting.Id,
            $"جلسه والد–معلم: {meeting.Student?.FirstName ?? "دانش‌آموز"} {meeting.Student?.LastName ?? ""}".Trim(),
            meeting.TeacherStaffId, meeting.StudentId, meeting.ScheduledStartUtc, meeting.ScheduledEndUtc, active: true);
        await auditService.LogAsync(nameof(ParentMeetingRequest), meeting.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"تأیید زمان جلسه توسط والد: {ParentMeetingRequest.ToFa(before)} → {ParentMeetingRequest.ToFa(meeting.Status)} برای {PersianDateHelper.ToJalaliDateTimeString(slot.Value)}.",
            schoolId: meeting.SchoolId);
        TempData["Success"] = "زمان جلسه تأیید شد و در تقویم شما و معلم ثبت شد.";
        return RedirectToAction(nameof(Child), new { id = studentId });
    }

    /// <summary>
    /// OR-07.1 TASK 03: پیشنهاد زمان جایگزین توسط والد (ثبت در ProposedSlotsFaCsv و → TimeProposed برای بررسی معلم).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ParentProposeTime(Guid id, Guid studentId, string? slotsFa)
    {
        var guardian = await MyGuardianAsync();
        if (guardian is null) return View("NoProfile");
        var meeting = await db.ParentMeetingRequests.FirstOrDefaultAsync(m =>
            m.Id == id && m.GuardianId == guardian!.Id && !m.IsDeleted);
        if (meeting is null) return NotFound();
        if (meeting.Status is ParentMeetingStatus.Completed or ParentMeetingStatus.Rejected or ParentMeetingStatus.Cancelled)
        {
            TempData["Error"] = "این جلسه خاتمه یافته است.";
            return RedirectToAction(nameof(Child), new { id = studentId });
        }
        if (string.IsNullOrWhiteSpace(slotsFa) || FirstSlot(slotsFa) is null)
        {
            TempData["Error"] = "زمان پیشنهادی نامعتبر است؛ لطفاً تاریخ شمسی معتبر مانند 1405/10/12 14:30 وارد کنید.";
            return RedirectToAction(nameof(Child), new { id = studentId });
        }
        // OR-07.2.3 TASK 01: پیشنهاد زمان جایگزینِ گذشته نیز مجاز نیست.
        var pastErr = ParentMeetingTimingRules.ValidateProposedSlotsFa(slotsFa, DateTime.UtcNow);
        if (pastErr is not null)
        {
            TempData["Error"] = pastErr;
            return RedirectToAction(nameof(Child), new { id = studentId });
        }
        var before = meeting.Status;
        meeting.ProposedSlotsFaCsv = slotsFa.Trim();
        meeting.Status = ParentMeetingStatus.TimeProposed;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(ParentMeetingRequest), meeting.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"پیشنهاد زمان جایگزین توسط والد ({slotsFa.Trim()}): {ParentMeetingRequest.ToFa(before)} → {ParentMeetingRequest.ToFa(meeting.Status)}.",
            schoolId: meeting.SchoolId);
        TempData["Success"] = "زمان پیشنهادی شما ثبت شد و برای تأیید معلم ارسال شد.";
        return RedirectToAction(nameof(Child), new { id = studentId });
    }

    /// <summary>OR-07.1 TASK 03: اولین زمان پیشنهادی معتبر شمسی → UTC (زیرساخت مشترک تاریخ).</summary>
    // OR-07.2.3 TASK 01: تک‌منبع مشترک — از PersianDateHelper.FirstSlotUtc (همان منطق یکسان در معلم/والد/مدیر)
    private static DateTime? FirstSlot(string? csv) => PersianDateHelper.FirstSlotUtc(csv);

    /// <summary>لغو درخواست توسط والد (در وضعیت‌های قابل لغو) + دلیل اختیاری (OR-07.1).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelMeeting(Guid id, Guid studentId, string? reasonFa = null)
    {
        var guardian = await MyGuardianAsync();
        if (guardian is null) return View("NoProfile");
        var meeting = await db.ParentMeetingRequests.Include(m => m.Student).FirstOrDefaultAsync(m =>
            m.Id == id && m.GuardianId == guardian!.Id && !m.IsDeleted);
        if (meeting is null) return NotFound();
        if (meeting.Status is ParentMeetingStatus.Completed or ParentMeetingStatus.Rejected)
        {
            TempData["Error"] = "امکان لغو این درخواست وجود ندارد.";
            return RedirectToAction(nameof(Child), new { id = studentId });
        }
        var beforeStatus = meeting.Status;
        meeting.Status = ParentMeetingStatus.Cancelled;
        meeting.CancellationReasonFa = string.IsNullOrWhiteSpace(reasonFa) ? meeting.CancellationReasonFa : reasonFa.Trim();
        meeting.RespondedAtUtc = DateTime.UtcNow;
        meeting.RespondedByUserId = UserId;
        await db.SaveChangesAsync();
        // OR-07.1 TASK 02: لغو جلسه → رویداد تقویم مرتبط (با کلید meeting.Id) به Cancelled تغییر می‌یابد
        await calendarSync.SyncParentMeetingAsync(meeting.SchoolId, meeting.Id,
            $"جلسه والد–معلم: {meeting.Student?.FirstName ?? "دانش‌آموز"} {meeting.Student?.LastName ?? ""}".Trim(),
            meeting.TeacherStaffId, meeting.StudentId, meeting.ScheduledStartUtc, meeting.ScheduledEndUtc,
            active: false);
        await auditService.LogAsync(nameof(ParentMeetingRequest), meeting.Id.ToString(),
            SchoolYar.Domain.Entities.AuditAction.StatusChange,
            summaryFa: $"لغو درخواست جلسه توسط والد — وضعیت {ParentMeetingRequest.ToFa(beforeStatus)} → {ParentMeetingRequest.ToFa(meeting.Status)}.",
            schoolId: meeting.SchoolId);
        TempData["Success"] = "درخواست لغو شد.";
        return RedirectToAction(nameof(Child), new { id = studentId });
    }

    // ===================== OR-07.2.2 TASK 02: جزئیات جلسه برای والد (فقط اطلاعات قابل انتشار) =====================

    /// <summary>
    /// OR-07.2.2 TASK 02: نمای جزئیات جلسه از دید والد (جای لینک اشتباه به MeetingsAdmin که AccessDenied می‌داد).
    /// فقط جلسات مرتبط با فرزند همین والد؛ فقط اطلاعات عمومی/قابل انتشار (بدون یادداشت محرمانه/داخلی).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> MeetingDetails(Guid id)
    {
        var guardian = await MyGuardianAsync();
        if (guardian is null) return View("NoProfile");
        var allowed = await db.StudentGuardians.AsNoTracking().AnyAsync(l => l.GuardianId == guardian.Id && l.StudentId == (db.ParentMeetingRequests.Where(m => m.Id == id).Select(m => m.StudentId).FirstOrDefault()));
        var m = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Include(x => x.Student).ThenInclude(s => s!.Classroom)
            .Include(x => x.TeacherStaff).Include(x => x.Subject)
            .FirstOrDefaultAsync(x => x.Id == id && x.GuardianId == guardian.Id && !x.IsDeleted);
        if (m is null) return NotFound();

        // اقدامات پیگیری مرتبط (فقط برای همین دانش‌آموز و جلسه — اطلاعات وضعیت/مهلت/نتیجه؛ نه یادداشت داخلی)
        var followUps = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.MeetingId == m.Id && a.SchoolId == m.SchoolId && !a.IsDeleted)
            .OrderBy(a => a.CreatedAt).ToListAsync();

        ViewData["Meeting"] = m;
        ViewData["FollowUps"] = followUps;
        // OR-07.2.3 TASK 02: وضعیت کامل‌بودن یکپارچه با در نظر گرفتن اقدامات پیگیری
        ViewData["Completeness"] = ParentMeetingCompletenessRules.Classify(m, DateTime.UtcNow, followUps);
        ViewData["Title"] = "جزئیات جلسه";
        return View();
    }

    /// <summary>
    /// OR-07.2.3 TASK 04: PDF عمومی صورت‌جلسه برای والد (قابل چاپ — بدون یادداشت محرمانه/داخلی).
    /// کنترل دسترسی در خود تولید سند: فقط جلسات همین والد (GuardianId == این والد و سرپرست فرزند).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> MeetingMinutesPdf(Guid id)
    {
        var guardian = await MyGuardianAsync();
        if (guardian is null) return Forbid();
        var m = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Include(x => x.Student).ThenInclude(s => s!.Classroom)
            .Include(x => x.TeacherStaff)
            .FirstOrDefaultAsync(x => x.Id == id && x.GuardianId == guardian.Id && !x.IsDeleted);
        if (m is null) return NotFound();
        var actions = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.MeetingId == m.Id && a.SchoolId == m.SchoolId && !a.IsDeleted)
            .OrderByDescending(a => a.CreatedAt).ToListAsync();
        var school = await db.Schools.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.SchoolId == m.SchoolId);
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
        var header = new SchoolYar.Infrastructure.Services.ReportSchoolHeader(
            school?.DisplayName ?? school?.Name ?? "مدرسه‌یار",
            school?.SchoolCode ?? school?.ShortName,
            school?.Address, school?.Phone, school?.Email, school?.Website, logo);
        // نسخهٔ عمومی: internalVersion=false — یادداشت محرمانه هرگز به این سند وارد نمی‌شود
        var input = SchoolYar.Web.Services.MeetingMinutesReportBuilder.Build(header, m, actions, internalVersion: false);
        var bytes = pdfReport.Generate(input);
        return File(bytes, "application/pdf", $"meeting-minutes-public-{m.Id:N}.pdf");
    }

    /// <summary>
    /// OR-07.2.4 TASK 01: نسخهٔ چاپی HTML صورت‌جلسه (عمومی — بدون یادداشت محرمانه) برای مرورگرهایی که
    /// دانلود PDF را در سطح کلاینت مسدود می‌کنند (ERR_BLOCKED_BY_CLIENT). کاملاً از دادهٔ مجاز همان والد ساخته می‌شود.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> MeetingMinutesPrint(Guid id)
    {
        var guardian = await MyGuardianAsync();
        if (guardian is null) return Forbid();
        var m = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Include(x => x.Student).ThenInclude(s => s!.Classroom)
            .Include(x => x.TeacherStaff)
            .FirstOrDefaultAsync(x => x.Id == id && x.GuardianId == guardian.Id && !x.IsDeleted);
        if (m is null) return NotFound();
        var actions = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.MeetingId == m.Id && a.SchoolId == m.SchoolId && !a.IsDeleted)
            .OrderByDescending(a => a.CreatedAt).ToListAsync();
        ViewData["Meeting"] = m;
        ViewData["FollowUps"] = actions;
        ViewData["Completeness"] = ParentMeetingCompletenessRules.Classify(m, DateTime.UtcNow, actions);
        ViewData["Title"] = "صورت‌جلسه — نمای چاپ";
        return View();
    }

    public sealed class TrendPoint
    {
        public string Label { get; set; } = string.Empty;
        public double Value { get; set; }
    }

    public sealed class FeedbackRow
    {
        public string HomeworkTitle { get; set; } = string.Empty;
        public decimal? Score { get; set; }
        public decimal MaxScore { get; set; }
        public string? Feedback { get; set; }
    }

    public sealed class ParentMeetingSummaryRow
    {
        public Guid Id { get; set; }
        public ParentMeetingStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public string Badge { get; set; } = string.Empty;
        public string RequestedAtJalali { get; set; } = string.Empty;
        public string? ScheduledStartJalali { get; set; }
        public string? ResponseNote { get; set; }
        // OR-07.1 TASK 03: گردش کار کامل برای نمای والد
        public string ModeFa { get; set; } = string.Empty;
        public string? ReasonFa { get; set; }
        public string? TeacherProposedSlotsFa { get; set; }
        public string? ProposedSlotsFa { get; set; }
        public string? SharedSummaryFa { get; set; }
        public string? OutcomeFa { get; set; }
        public string? FollowUpActionsFa { get; set; }
        public string? CancellationReasonFa { get; set; }
        public string NextStepFa { get; set; } = string.Empty;
        /// <summary>آیا والد می‌تواند زمان پیشنهادی را تأیید کند؟</summary>
        public bool CanConfirmTime { get; set; }
        /// <summary>آیا والد می‌تواند زمان جایگزین پیشنهاد دهد/لغو کند؟</summary>
        public bool CanChangeOrCancel { get; set; }
    }

    public sealed class HomeworkParentRow
    {
        public string Title { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public DateTime? DueAtUtc { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public decimal? Score { get; set; }
    }

    public sealed class EventParentRow
    {
        public string Title { get; set; } = string.Empty;
        public DateTime StartUtc { get; set; }
        public string CategoryFa { get; set; } = string.Empty;
        public string Color { get; set; } = "#7f8c8d";
    }

    public sealed class AnnouncementParentRow
    {
        public string Title { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public string? LinkUrl { get; set; }
    }

    /// <summary>رویداد انضباطی/تشویقی قابل مشاهده برای والدین (Phase 6 §7 — فقط CanParentView).</summary>
    public sealed class DisciplineParentRow
    {
        public string TypeFa { get; set; } = string.Empty;
        public string DateJalali { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
    }
}