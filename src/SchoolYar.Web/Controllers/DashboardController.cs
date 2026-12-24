using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Identity;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;
using SchoolYar.Web.Services;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class DashboardController(
    SchoolYarDbContext db,
    UserManager<ApplicationUser> userManager,
    IPermissionEvaluator permissionEvaluator,
    IBellScheduleService bellSchedule) : Controller
{
    /// <summary>داشبورد فرماندهی: شاخص‌های روزانه، نمودارها، اقدامات در انتظار و هشدارهای هوشمند — همه از داده واقعی.</summary>
    public async Task<IActionResult> Index(Guid? yearId)
    {
        var user = await userManager.GetUserAsync(User);
        var schoolId = CurrentSchoolId();
        var role = user?.ActiveRole ?? string.Empty;
        var today = PersianDateHelper.TodayInTimeZone();

        // OR-08.1 TASK 00-1: مسیر اصلی «/» نقش‌محور است — هر نقش به داشبورد پرتال خودش هدایت می‌شود
        // (دانش‌آموز/والد/معلم/مشاور نباید داشبورد مدیریتی مدرسه و نام متقاضیان پذیرش را ببینند).
        // مدیرکل پلتفرم (بدون schoolId) همچنان داشبورد پلتفرم را می‌بیند.
        if (schoolId is not null)
        {
            switch (role)
            {
                case AppRoles.Student: return RedirectToAction("Dashboard", "StudentPortal");
                case AppRoles.Parent: return RedirectToAction("Index", "ParentPortal");
                case AppRoles.Teacher: return RedirectToAction("Index", "TeacherPortal");
                case AppRoles.Counselor: return RedirectToAction("Index", "Counselor");
            }
        }

        var model = new DashboardViewModel
        {
            ActiveRole = role,
            TodayJalali = PersianDateHelper.ToJalaliString(today),
            SchoolName = schoolId is null
                ? "پلتفرم"
                : (await db.Schools.Where(s => s.SchoolId == schoolId).Select(s => s.Name).FirstOrDefaultAsync()) ?? "—",
        };

        if (schoolId is null)
        {
            model.StudentCount = await db.Students.IgnoreQueryFilters().CountAsync();
            return View(model);
        }

        var sid = schoolId.Value;
        var perms = user is not null
            ? await permissionEvaluator.GetEffectivePermissionsAsync(user.Id, role)
            : new HashSet<string>();
        bool Can(string p) => perms.Contains("*") || perms.Contains(p);

        model.StudentCount = await db.Students.CountAsync(s => s.SchoolId == sid && s.Status == StudentStatus.Active);
        model.GuardianCount = await db.Guardians.CountAsync(g => g.SchoolId == sid && g.IsActive);
        model.StaffCount = await db.StaffMembers.CountAsync(s => s.SchoolId == sid && s.IsActive);
        model.UnreadMessageCount = user is null ? 0 : await db.Messages.CountAsync(m => m.RecipientUserId == user.Id && !m.IsRead);
        var currentYearInfo = await db.AcademicYears.Where(y => y.SchoolId == sid && y.IsCurrent)
            .Select(y => new { y.Id, y.Title }).FirstOrDefaultAsync();
        var currentYear = currentYearInfo?.Id ?? default(Guid);
        var operationalYearId = currentYearInfo?.Id; // سال عملیاتی جاری (IsCurrent) — مبنای «کارهای امروز»؛ مستقل از سال نمایشی/مرور
        model.ClassroomCount = await db.Classrooms.CountAsync(c => c.SchoolId == sid && c.IsActive
            && (currentYear.Equals(default(Guid)) || c.AcademicYearId == currentYear));

        // سال نمایشی (سربرگ): فقط روی پنجرهٔ نمایش نمرات اثر دارد؛ سال فعال کل مدرسه تغییر نمی‌کند.
        if (yearId is Guid yid && yid != currentYear)
        {
            var displayYear = await db.AcademicYears
                .Where(y => y.SchoolId == sid && y.Id == yid && !y.IsDeleted)
                .Select(y => new { y.Id, y.Title }).FirstOrDefaultAsync();
            if (displayYear is not null)
            {
                model.DisplayYearId = displayYear.Id;
                model.DisplayYearTitle = displayYear.Title;
                model.IsDisplayYearDifferent = true;
                currentYear = displayYear.Id;
                currentYearInfo = displayYear;
            }
        }
        else if (currentYearInfo is not null)
        {
            model.DisplayYearId = currentYear;
            model.DisplayYearTitle = currentYearInfo.Title;
        }

        await FillAttendanceAsync(sid, today, model);
        await FillFinanceAsync(sid, today, model, Can);
        await FillGradingAsync(sid, model, Can, currentYear, currentYearInfo?.Title);
        await FillTodayScheduleAsync(sid, today, model);
        await FillActionsAndAlertsAsync(sid, model, Can, operationalYearId);

        // OR-07.2.2 TASK 01: شمارندهٔ صف تأیید اقدامات پیگیری جلسات + معوق‌ها (برای لینک مستقیم مدیر از داشبورد)
        if (Can(SchoolYar.Domain.Security.Permissions.ScheduleView))
        {
            ViewData["FollowUpsAwaitingReview"] = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
                .CountAsync(a => a.SchoolId == sid && !a.IsDeleted && a.Status == FollowUpActionStatus.SubmittedForApproval);
            ViewData["FollowUpsOverdueCount"] = await db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
                .CountAsync(a => a.SchoolId == sid && !a.IsDeleted
                    && (a.Status == FollowUpActionStatus.Pending || a.Status == FollowUpActionStatus.InProgress || a.Status == FollowUpActionStatus.NeedsRevision)
                    && a.DueAtUtc != null && a.DueAtUtc < DateTime.UtcNow);
        }

        return View(model);
    }

    private async Task FillAttendanceAsync(Guid sid, DateTime today, DashboardViewModel model)
    {
        var todayRecords = await db.AttendanceRecords
            .Where(a => a.SchoolId == sid && a.Date == today)
            .Select(a => new { a.StudentId, a.ClassroomId, a.Status }).ToListAsync();
        var todayStatuses = todayRecords.Select(a => a.Status).ToList();
        model.TodayAttendanceRate = todayStatuses.Count > 0 ? AttendanceRules.ComputeAttendanceRate(todayStatuses) : null;
        model.TodayAbsentCount = todayStatuses.Count(s => s == AttendanceStatus.Absent);

        // سه‌وضعیت «ثبت‌نشده / ناقص / کامل» — مبنا: پوشش دانش‌آموزان و کلاس‌های فعال امروز.
        // این تمایز از «نرخ ٪» مهم است: صفر غیبت با ثبت‌نکردن Today یکی نیستند.
        var recordedStudents = todayRecords.Select(a => a.StudentId).Distinct().Count();
        var recordedClassrooms = todayRecords.Select(a => a.ClassroomId).Distinct().Count();
        if (todayRecords.Count == 0)
        {
            model.TodayAttendanceState = TodayAttendanceState.NotRecorded;
            model.TodayAttendanceDetail = "حضور امروز هنوز ثبت نشده است.";
        }
        else if (recordedStudents < model.StudentCount || recordedClassrooms < model.ClassroomCount)
        {
            model.TodayAttendanceState = TodayAttendanceState.Partial;
            model.TodayAttendanceDetail =
                $"ثبت ناقص: {recordedStudents} از {model.StudentCount} دانش‌آموز و {recordedClassrooms} از {model.ClassroomCount} کلاس.";
        }
        else
        {
            model.TodayAttendanceState = TodayAttendanceState.Complete;
            model.TodayAttendanceDetail = model.TodayAbsentCount == 0
                ? "ثبت کامل امروز — بدون غیبت بدون توجیه."
                : "ثبت کامل امروز.";
        }

        var daysSinceSat = ((int)today.DayOfWeek - 6 + 7) % 7;
        var weekStart = today.AddDays(-daysSinceSat);
        var weekRecords = await db.AttendanceRecords
            .Where(a => a.SchoolId == sid && a.Date >= weekStart && a.Date <= today)
            .Select(a => new { a.Date, a.Status }).ToListAsync();
        var byDate = weekRecords.GroupBy(a => a.Date.Date).ToDictionary(g => g.Key, g => g.Select(x => x.Status).ToList());

        // تعطیلی‌های رسمی/مدرسه در بازهٔ هفته (از تقویم) — روز تعطیل ≠ «حضور ثبت نشده»
        var weekEndUtc = PersianDateHelper.LocalToUtc(today.AddDays(1));
        var weekStartUtc = PersianDateHelper.LocalToUtc(weekStart);
        var holidayDates = await db.SchoolCalendarEvents
            .Where(e => e.SchoolId == sid && e.Category == CalendarEventCategory.Holiday
                && e.Status == CalendarEventStatus.Planned
                && e.StartUtc < weekEndUtc && weekStartUtc < (e.EndUtc ?? e.StartUtc.AddHours(24)))
            .Select(e => new { e.StartUtc, e.EndUtc }).ToListAsync();

        model.WeeklyAttendance = Enumerable.Range(0, daysSinceSat + 1).Select(offset =>
        {
            var d = weekStart.AddDays(offset);
            var isHoliday = holidayDates.Any(h =>
            {
                var s = PersianDateHelper.UtcToLocal(h.StartUtc).Date;
                var en = PersianDateHelper.UtcToLocal(h.EndUtc ?? h.StartUtc.AddHours(24)).Date;
                return d >= s && d <= en;
            });
            if (isHoliday)
                return new WeeklyAttendancePoint { Label = PersianDateHelper.DayOfWeekFa(d.DayOfWeek), Value = null, IsHoliday = true, Note = "تعطیلی مدرسه" };
            if (byDate.TryGetValue(d, out var list) && list.Count > 0)
                return new WeeklyAttendancePoint { Label = PersianDateHelper.DayOfWeekFa(d.DayOfWeek), Value = AttendanceRules.ComputeAttendanceRate(list), Note = "" };
            // روز گذشته بدون رکورد = «ثبت نشده» (نه صفر)؛ امروزِ ثبت‌نشده هم همین‌طور.
            return new WeeklyAttendancePoint { Label = PersianDateHelper.DayOfWeekFa(d.DayOfWeek), Value = null, IsHoliday = false, Note = "حضور ثبت نشده" };
        }).ToList();
    }

    private async Task FillFinanceAsync(Guid sid, DateTime today, DashboardViewModel model, Func<string, bool> can)
    {
        model.ShowFinance = can(Permissions.FinanceView);
        if (!model.ShowFinance) return;

        // خلاصه مالی بدون دوبارشماری:
        // - وصول‌شده = جمع پرداخت‌های ثبت‌شده.
        // - در انتظار = جمع اقساط Pending با سررسید >= امروز.
        // - معوق = جمع اقساطی که سررسیدشان گذشته و پرداخت نشده (Pending با سررسید < امروز یا وضعیت Overdue).
        // - مطالبات (KPI) = در انتظار + معوق (اقساط مبنای تفکیک‌اند؛ پرداخت‌ها جداگانه شمرده می‌شوند).
        var collected = await db.Payments.Where(p => p.SchoolId == sid).SumAsync(p => p.Amount);
        var installments = await db.Installments
            .Where(i => i.SchoolId == sid && i.Status != InstallmentStatus.Cancelled
                && (i.Status == InstallmentStatus.Pending || i.Status == InstallmentStatus.Overdue))
            .Select(i => new { i.Amount, i.DueDate, i.Status }).ToListAsync();
        var pending = installments.Where(i => i.Status == InstallmentStatus.Pending && i.DueDate >= today).Sum(i => i.Amount);
        var overdue = installments
            .Where(i => i.Status == InstallmentStatus.Overdue
                || (i.Status == InstallmentStatus.Pending && i.DueDate < today))
            .Sum(i => i.Amount);

        model.FinanceSummary = new FinanceSummaryModel
        {
            Collected = collected,
            Pending = pending,
            Overdue = overdue,
            Basis = "مبنای محاسبه: وصول‌شده از پرداخت‌های ثبت‌شده؛ در انتظار/معوق از اقساط صورت‌حساب‌های فعال (سررسید >= / < امروز).",
        };
        // کارت KPI: مطالبات مالی = مانده قابل پرداخت (در انتظار + معوق)
        model.FinancialReceivable = model.FinanceSummary.Receivable;

        model.DueInstallmentCount = await db.Installments
            .Where(i => i.SchoolId == sid && i.Status == InstallmentStatus.Pending && i.DueDate >= today && i.DueDate <= today.AddDays(7))
            .CountAsync();
        model.PendingApprovalExpenseCount = await db.Expenses
            .CountAsync(e => e.SchoolId == sid && e.Status == ExpenseStatus.PendingApproval);
    }

    private async Task FillGradingAsync(Guid sid, DashboardViewModel model, Func<string, bool> can, Guid currentYear, string? currentYearTitle)
    {
        model.ShowGrading = can(Permissions.GradingView);
        if (!model.ShowGrading) return;
        // پنجرهٔ محاسبه: فقط امتحان‌های سال تحصیلی جاری (اگر سال جاری تعریف شده باشد)
        var scoreQuery = db.Scores.Where(s => s.SchoolId == sid);
        if (currentYear != default(Guid))
        {
            scoreQuery = scoreQuery.Where(s => s.Exam.AcademicYearId == currentYear);
            model.GradingBasis = $"مبنای محاسبه: میانگین همهٔ نمرات امتحان‌های سال تحصیلی «{currentYearTitle}».";
        }
        else
        {
            model.GradingBasis = "مبنای محاسبه: میانگین همهٔ نمرات ثبت‌شده (سال تحصیلی جاری تعیین نشده است).";
        }
        var scoreData = await scoreQuery
            .Select(s => new { Grade = s.Student.Classroom.GradeLevel, s.ScoreValue, Max = s.Exam.MaxScore })
            .ToListAsync();
        var gradeNames = new Dictionary<int, string> { [7] = "هفتم", [8] = "هشتم", [9] = "نهم", [10] = "دهم", [11] = "یازدهم", [12] = "دوازدهم" };
        model.GradePerformances = scoreData.GroupBy(s => s.Grade).OrderBy(g => g.Key)
            .Select(g => new GradePerformance(
                gradeNames.TryGetValue(g.Key, out var nm) ? $"پایه {nm}" : $"پایه {g.Key}",
                Math.Round(g.Average(s => GradingRules.Percentage(s.ScoreValue, s.Max)), 1)))
            .ToList();
    }

    private async Task FillActionsAndAlertsAsync(Guid sid, DashboardViewModel model, Func<string, bool> can, Guid? operationalYearId = null)
    {
        // «کارهای امروز» فقط عملیات سال تحصیلی جاری را نشان می‌دهد؛ سوابق سال‌های قبل حذف/بازنویسی نمی‌شوند،
        // بلکه از طریق فهرست پذیرش (با فیلتر سال) قابل پیمایش باقی می‌مانند (TASK 02).
        var pendingAdmissionsQuery = db.AdmissionRequests.Where(a => a.SchoolId == sid);
        if (operationalYearId is Guid oy) pendingAdmissionsQuery = pendingAdmissionsQuery.Where(a => a.AcademicYearId == oy);
        var pendingAdmissions = await pendingAdmissionsQuery
            .Where(a => a.Status == AdmissionStatus.Submitted || a.Status == AdmissionStatus.UnderReview)
            .OrderBy(a => a.StatusChangedAt).Take(3)
            .Select(a => new DashboardActionItem(
                $"درخواست پذیرش: {a.ApplicantFirstName} {a.ApplicantLastName}",
                $"وضعیت: {AdmissionWorkflow.ToFa(a.Status)} — پایه {a.DesiredGrade}",
                $"/Admissions/Details/{a.Id}",
                a.Status == AdmissionStatus.Submitted ? "high" : "normal"))
            .ToListAsync();
        var pendingCountQuery = db.AdmissionRequests.Where(a => a.SchoolId == sid);
        if (operationalYearId is Guid oy2) pendingCountQuery = pendingCountQuery.Where(a => a.AcademicYearId == oy2);
        model.PendingAdmissionCount = await pendingCountQuery
            .CountAsync(a => a.Status != AdmissionStatus.Enrolled && a.Status != AdmissionStatus.Rejected);
        model.MyActions.AddRange(pendingAdmissions);

        if (model.TodayAbsentCount > 0 && can(Permissions.AttendanceView))
            model.MyActions.Add(new DashboardActionItem("پیگیری غیبت امروز",
                model.TodayAbsentCount >= 5
                    ? $"{model.TodayAbsentCount} دانش‌آموز امروز غایب بدون توجیه هستند — وضعیت بالا؛ بررسی و پیگیری توصیه می‌شود."
                    : $"{model.TodayAbsentCount} دانش‌آموز امروز غایب بدون توجیه هستند.",
                "/Attendance/Report", model.TodayAbsentCount >= 5 ? "high" : "normal"));
        if (model.PendingApprovalExpenseCount > 0 && can(Permissions.ExpenseApprove))
            model.MyActions.Add(new DashboardActionItem("تأیید هزینه‌ها", $"{model.PendingApprovalExpenseCount} هزینه در انتظار تأیید شماست.", "/Expenses", "normal"));
        if (model.DueInstallmentCount > 0 && can(Permissions.FinanceView))
            model.MyActions.Add(new DashboardActionItem("اقساط در سررسید", $"{model.DueInstallmentCount} قسط شهریه تا یک هفته سررسید می‌شود.", "/Finance", "normal"));

        // هشدارهای تکراری حذف/ادغام شدند:
        // - «اقساط در سررسید» فقط در اقدامات می‌ماند (هشدار تکراری با همان شرط حذف شد).
        // - سیگنال غیبت بالا (≥۵) در همان اقدام غیبت ادغام شد (اولویت high).
        var weak = model.GradePerformances.Where(g => g.Percentage < 60).OrderBy(g => g.Percentage).FirstOrDefault();
        if (weak is not null)
            model.SmartAlerts.Add(new DashboardAlert("bi-graph-down-arrow", $"میانگین عملکرد {weak.GradeName} پایین است ({weak.Percentage}%). نیاز به بررسی آموزشی.", "/Grading", "warning"));
        if (model.PendingAdmissionCount > 0)
            model.SmartAlerts.Add(new DashboardAlert("bi-clipboard-plus", $"{model.PendingAdmissionCount} درخواست پذیرش در جریان است.", "/Admissions", "info"));
    }

    /// <summary>
    /// تایم‌لاین «برنامه امروز» — تجمیع منابع واقعی: برنامه هفتگی (زنگ‌های درسی)،
    /// رویدادهای تقویم، کلاس‌های مجازی و آزمون‌های امروز. رویدادهای تکراری حذف و بر اساس ساعت مرتب می‌شوند.
    /// </summary>
    private async Task FillTodayScheduleAsync(Guid sid, DateTime today, DashboardViewModel model)
    {
        var items = new List<TodayScheduleItem>();
        // نگاشت DayOfWeek به قرارداد برنامه هفتگی (0=شنبه … 6=جمعه)
        var scheduleDay = today.DayOfWeek switch
        {
            DayOfWeek.Saturday => 0, DayOfWeek.Sunday => 1, DayOfWeek.Monday => 2,
            DayOfWeek.Tuesday => 3, DayOfWeek.Wednesday => 4, DayOfWeek.Thursday => 5,
            _ => 6,
        };

        // OR-06 TASK 03: منبع ساعت‌بندی، الگوی تعریف‌شدهٔ مدرسه است (زنگ‌ها + تفریح)؛
        // اگر مدرسه الگویی تعریف نکرده باشد ساعت نمایش داده نمی‌شود (داده ساختگی نمی‌سازیم).
        var bellPattern = await bellSchedule.GetDayPatternAsync(sid, null, scheduleDay, today);
        var bellRows = bellPattern.Rows;
        // OR-06.1 TASK 03: اگر هیچ الگوی ساعت‌بندی تعریف نشده، پیام روشن + لینک تکمیل تنظیمات به مدیر
        if (bellRows.Count == 0 && !bellPattern.IsHoliday)
            ViewData["NoBellSchedule"] = true;
        string FormatTime(TimeSpan t) => $"{t.Hours:00}:{t.Minutes:00}";
        if (bellPattern.IsHoliday)
        {
            items.Add(new TodayScheduleItem
            {
                Time = "",
                Title = (bellPattern.Override?.Title ?? "روز تعطیل").Trim(),
                TypeFa = "تعطیلی",
                ClassName = "",
                Meta = "امروز تعطیل است؛ برنامهٔ درسی برگزار نمی‌شود.",
                Url = "/SchoolCalendar",
                Color = "amber",
                SortMinutes = 0,
            });
        }

        // ۱) زنگ‌های درسی امروز (برنامه هفتگی)
        var slots = await db.ScheduleSlots
            .Where(s => s.SchoolId == sid && s.DayOfWeek == scheduleDay && !s.IsDeleted)
            .Select(s => new { s.PeriodIndex, Subject = s.Subject.Name, Classroom = s.Classroom.Name })
            .ToListAsync();
        foreach (var slot in slots)
        {
            var window = BellScheduleResolver.LessonWindow(bellRows, slot.PeriodIndex);
            var minutes = window is null ? slot.PeriodIndex * 100 : (int)window.Value.Start.TotalMinutes;
            var timeFa = window is null ? "" : FormatTime(window.Value.Start);
            items.Add(new TodayScheduleItem
            {
                Time = timeFa,
                Title = slot.Subject,
                TypeFa = "زنگ درس",
                ClassName = slot.Classroom,
                Meta = window is null
                    ? $"زنگ {slot.PeriodIndex} — کلاس {slot.Classroom}"
                    : $"زنگ {slot.PeriodIndex} ({FormatTime(window.Value.Start)}–{FormatTime(window.Value.End)}) — کلاس {slot.Classroom}",
                Url = "/Schedules",
                Color = "teal",
                SortMinutes = minutes,
            });
        }
        await FillTodaySchedulePart2Async(sid, today, model, items);
    }
    private async Task FillTodaySchedulePart2Async(Guid sid, DateTime today, DashboardViewModel model, List<TodayScheduleItem> items)
    {
        var dayStartUtc = PersianDateHelper.LocalToUtc(today);
        var dayEndUtc = PersianDateHelper.LocalToUtc(today.AddDays(1));

        // ۲) رویدادهای تقویم امروز (دسته‌های همگام‌شده در منابع مستقل می‌آیند؛ از تکرار جلوگیری می‌کنیم)
        var calendarEvents = await db.SchoolCalendarEvents
            .Where(e => e.SchoolId == sid && e.Status == CalendarEventStatus.Planned && !e.IsDeleted
                && e.StartUtc < dayEndUtc && dayStartUtc < (e.EndUtc ?? e.StartUtc.AddHours(24)))
            .Select(e => new { e.Title, e.Category, e.StartUtc, e.Location })
            .ToListAsync();
        foreach (var ev in calendarEvents)
        {
            if (ev.Category is CalendarEventCategory.VirtualClass or CalendarEventCategory.HomeworkDeadline or CalendarEventCategory.Exam)
                continue;
            var localStart = PersianDateHelper.UtcToLocal(ev.StartUtc);
            items.Add(new TodayScheduleItem
            {
                Time = $"{localStart.Hour:00}:{localStart.Minute:00}",
                Title = ev.Title,
                TypeFa = CalendarRules.ToFa(ev.Category),
                Meta = ev.Location,
                Url = "/SchoolCalendar",
                Color = ev.Category == CalendarEventCategory.Holiday ? "amber" : "blue",
                SortMinutes = localStart.Hour * 60 + localStart.Minute,
            });
        }

        // ۳) کلاس‌های مجازی امروز (پایان‌یافته/لغوشده در «برنامه امروز» نمایش داده نمی‌شوند)
        var vcSessions = await db.VirtualClassSessions
            .Where(s => s.SchoolId == sid && !s.IsDeleted
                && (s.Status == VirtualSessionStatus.Scheduled || s.Status == VirtualSessionStatus.WaitingForTeacher || s.Status == VirtualSessionStatus.Live)
                && s.ScheduledStartUtc < dayEndUtc && dayStartUtc < s.ScheduledStartUtc.AddHours(24))
            .Select(s => new { s.Title, s.Classroom.Name, s.ScheduledStartUtc, s.Status })
            .ToListAsync();
        foreach (var vc in vcSessions)
        {
            var localStart = PersianDateHelper.UtcToLocal(vc.ScheduledStartUtc);
            items.Add(new TodayScheduleItem
            {
                Time = $"{localStart.Hour:00}:{localStart.Minute:00}",
                Title = vc.Title ?? ("کلاس مجازی " + vc.Name),
                TypeFa = "کلاس مجازی",
                ClassName = vc.Name,
                Meta = VirtualClassServer.ToFa(vc.Status),
                Url = "/VirtualClass/Sessions",
                Color = "purple",
                SortMinutes = localStart.Hour * 60 + localStart.Minute,
            });
        }

        // ۴) آزمون‌های امروز (ساعت مشخصی ندارند؛ بعد از زنگ‌ها نمایش داده می‌شوند)
        var exams = await db.Exams
            .Where(e => e.SchoolId == sid && e.Date == today && !e.IsDeleted)
            .Select(e => new { e.Title, e.Subject, e.Classroom.Name })
            .ToListAsync();
        foreach (var ex in exams)
        {
            items.Add(new TodayScheduleItem
            {
                Time = "",
                Title = ex.Title,
                TypeFa = "آزمون",
                ClassName = ex.Name,
                Meta = ex.Subject,
                Url = "/Grading",
                Color = "red",
                SortMinutes = 12 * 60 + 59,
            });
        }

        // حذف تکراری (عنوان+ساعت) و مرتب‌سازی بر اساس ساعت
        model.TodaySchedule = items
            .GroupBy(i => (i.Title, i.Time))
            .Select(g => g.First())
            .OrderBy(i => i.SortMinutes)
            .ToList();
    }

    private Guid? CurrentSchoolId()
    {
        var value = User.FindFirst("school_id")?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }
}