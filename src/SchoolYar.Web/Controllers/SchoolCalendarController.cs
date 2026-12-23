using System.Globalization;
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
/// تقویم جامع مدرسه (Phase 3.6) — نماهای ماهانه/روزانه/فهرست با تقویم هجری شمسی،
/// شروع هفته از شنبه، دسته‌بندی رنگی و فیلتر مخاطب. رویدادهای تکالیف/کلاس مجازی
/// به‌صورت خودکار از ماژول اصلی منعکس می‌شوند (ICalendarSyncService).
/// </summary>
[Authorize]
// TASK 05: مجوز CalendarView در سطح کلاس، دانش‌آموز و والد را از تقویم محروم می‌کرد.
// هر چهار اکشن نمایشی (Index/Week/Day/List) پیش‌تر با نقش و مخاطب محدود شده‌اند
// (CalendarRules.IsVisibleTo + CategoryVisibleForRole) و اکشن‌های مدیریتی CalendarManage اختصاصی دارند.
public class SchoolCalendarController(SchoolYarDbContext db, IAuditService audit, SchoolYar.Web.Services.IBellScheduleService bellSchedule) : Controller
{
    private static readonly PersianCalendar Cal = new();
    private Guid? SchoolId => Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;
    private Guid? UserId => Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;
    private string ActiveRole => User.FindFirst("active_role")?.Value ?? "";

    /// <summary>
    /// فیلتر دسته‌بندی رویدادها بر اساس نقش فعال (§8 Phase 3.2):
    /// دانش‌آموز: کلاس/تکلیف/آزمون/رویداد مدرسه — معلم: تدریس/مجازی/مهلت/جلسات — والد: فرزند/جلسات/اطلاعیه.
    /// کادر و مدیر: همهٔ دسته‌ها.
    /// </summary>
    private bool CategoryVisibleForRole(CalendarEventCategory category)
    {
        var allowed = ActiveRole switch
        {
            Domain.Security.AppRoles.Student => new[]
            {
                CalendarEventCategory.ClassSchedule, CalendarEventCategory.VirtualClass, CalendarEventCategory.Exam,
                CalendarEventCategory.HomeworkDeadline, CalendarEventCategory.Occasion, CalendarEventCategory.Trip,
                CalendarEventCategory.Competition, CalendarEventCategory.ParentMeeting, CalendarEventCategory.Counseling,
            },
            Domain.Security.AppRoles.Teacher => new[]
            {
                CalendarEventCategory.ClassSchedule, CalendarEventCategory.VirtualClass, CalendarEventCategory.Exam,
                CalendarEventCategory.HomeworkDeadline, CalendarEventCategory.StaffMeeting, CalendarEventCategory.ParentMeeting,
                CalendarEventCategory.Occasion, CalendarEventCategory.Counseling,
            },
            Domain.Security.AppRoles.Parent => new[]
            {
                CalendarEventCategory.ParentMeeting, CalendarEventCategory.Occasion, CalendarEventCategory.Holiday,
                CalendarEventCategory.Exam, CalendarEventCategory.Trip, CalendarEventCategory.Competition,
            },
            _ => null, // کادر آموزشی/اداری — همهٔ دسته‌ها
        };
        return allowed is null || allowed.Contains(category);
    }

    public sealed class CalendarEventRow
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string CategoryFa { get; set; } = string.Empty;
        public string Color { get; set; } = "#7f8c8d";
        public DateTime StartUtc { get; set; }
        public string? Location { get; set; }
        public string TimeFa { get; set; } = string.Empty;
        public bool IsAuto { get; set; }
        /// <summary>لینک جزئیات مرتبط (رویدادهای خودکار → ماژول اصلی؛ دستی → نمای روز).</summary>
        public string? LinkUrl { get; set; }
    }

    public sealed class CalendarDay
    {
        public int DayOfMonth { get; set; }
        public bool IsCurrentMonth { get; set; }
        public bool IsToday { get; set; }
        public bool IsFriday { get; set; }
        public string JalaliDate { get; set; } = string.Empty;
        public List<CalendarEventRow> Events { get; set; } = [];
    }

    /// <summary>نمای ماهانهٔ شمسی (شبکه ۶×۷، شروع هفته از شنبه).</summary>
    [HttpGet]
    public async Task<IActionResult> Index(int? jy, int? jm)
    {
        var today = PersianDateHelper.TodayInTimeZone();
        var year = jy is int y ? y : Cal.GetYear(today);
        var month = jm is int m && m is >= 1 and <= 12 ? m : Cal.GetMonth(today);

        var firstOfMonth = Cal.ToDateTime(year, month, 1, 0, 0, 0, 0);
        int offset = ((int)Cal.GetDayOfWeek(firstOfMonth) + 1) % 7; // شنبه=0 … جمعه=6
        var gridStart = firstOfMonth.AddDays(-offset);

        var (rangeStart, rangeEnd) = UtcRange(gridStart, gridStart.AddDays(42));
        var events = await db.SchoolCalendarEvents.IgnoreQueryFilters()
            .Where(e => e.SchoolId == SchoolId && !e.IsDeleted && e.Status == CalendarEventStatus.Planned
                        && e.StartUtc <= rangeEnd && (e.EndUtc == null || e.EndUtc >= rangeStart))
            .OrderBy(e => e.StartUtc).ToListAsync();

        var days = new List<CalendarDay>();
        for (var i = 0; i < 42; i++)
        {
            var d = gridStart.AddDays(i);
            var (dStart, dEnd) = UtcRange(d, d.AddDays(1));
            var dayEvents = events
                .Where(e => CalendarRules.IsVisibleTo(e, ActiveRole) && CategoryVisibleForRole(e.Category))
                .SelectMany(e => CalendarRules.ExpandOccurrences(e, dStart, dEnd.AddTicks(-1))
                    .Select(o => new CalendarEventRow
                    {
                        Id = e.Id, Title = e.Title, CategoryFa = CalendarRules.ToFa(e.Category),
                        Color = e.ColorHex ?? CalendarRules.DefaultColor(e.Category),
                        StartUtc = o, Location = e.Location, IsAuto = e.Source != CalendarEventSource.Manual,
                        LinkUrl = BuildEventLink(e),
                        TimeFa = TimePart(o),
                    }))
                .DistinctBy(x => (x.Id, x.StartUtc)).OrderBy(x => x.StartUtc).ToList();
            days.Add(new CalendarDay
            {
                DayOfMonth = Cal.GetDayOfMonth(d),
                IsCurrentMonth = Cal.GetMonth(d) == month && Cal.GetYear(d) == year,
                IsToday = d == today,
                IsFriday = Cal.GetDayOfWeek(d) == DayOfWeek.Friday,
                JalaliDate = PersianDateHelper.ToJalaliString(d),
                Events = dayEvents,
            });
        }

        ViewData["JalaliYear"] = year;
        ViewData["JalaliMonth"] = month;
        ViewData["MonthNameFa"] = MonthNameFa(month);
        ViewData["Days"] = days;
        ViewData["TodayJalali"] = PersianDateHelper.ToJalaliString(today);
        return View(days);
    }

    private static (DateTime StartUtc, DateTime EndUtc) UtcRange(DateTime fromLocal, DateTime toLocalExclusive)
        => (PersianDateHelper.JalaliToUtc(fromLocal), PersianDateHelper.JalaliToUtc(toLocalExclusive));

    /// <summary>لینک جزئیات رویداد بر اساس منبع و نقش کاربر.</summary>
    private string? BuildEventLink(SchoolCalendarEvent e)
    {
        if (e.SourceId is null) return null;
        return e.Source switch
        {
            CalendarEventSource.Homework => ActiveRole == Domain.Security.AppRoles.Student
                ? $"/StudentPortal/Homework/{e.SourceId}" : $"/Homework/Details/{e.SourceId}",
            CalendarEventSource.VirtualSession => $"/VirtualClass/Join/{e.SourceId}",
            _ => null,
        };
    }

    /// <summary>نمای هفتگی (شنبه تا جمعه).</summary>
    [HttpGet]
    public async Task<IActionResult> Week(string? date)
    {
        var day = PersianDateHelper.TodayInTimeZone();
        if (!string.IsNullOrWhiteSpace(date) && PersianDateHelper.TryParseJalali(date, out var parsed))
            day = parsed.Date;
        int offsetToSaturday = ((int)day.DayOfWeek + 1) % 7; // شنبه=0 … جمعه=6
        var weekStart = day.AddDays(-offsetToSaturday);
        var (rangeStart, rangeEnd) = UtcRange(weekStart, weekStart.AddDays(7));

        var events = await db.SchoolCalendarEvents.IgnoreQueryFilters()
            .Where(e => e.SchoolId == SchoolId && !e.IsDeleted && e.Status == CalendarEventStatus.Planned
                        && e.StartUtc <= rangeEnd && (e.EndUtc == null || e.EndUtc >= rangeStart))
            .OrderBy(e => e.StartUtc).ToListAsync();

        var days = new List<CalendarDay>();
        for (var i = 0; i < 7; i++)
        {
            var d = weekStart.AddDays(i);
            var (dStart, dEnd) = UtcRange(d, d.AddDays(1));
            var dayEvents = events
                .Where(e => CalendarRules.IsVisibleTo(e, ActiveRole) && CategoryVisibleForRole(e.Category))
                .SelectMany(e => CalendarRules.ExpandOccurrences(e, dStart, dEnd.AddTicks(-1))
                    .Select(o => new CalendarEventRow
                    {
                        Id = e.Id, Title = e.Title, CategoryFa = CalendarRules.ToFa(e.Category),
                        Color = e.ColorHex ?? CalendarRules.DefaultColor(e.Category),
                        StartUtc = o, Location = e.Location, IsAuto = e.Source != CalendarEventSource.Manual,
                        LinkUrl = BuildEventLink(e),
                        TimeFa = TimePart(o),
                    }))
                .DistinctBy(x => (x.Id, x.StartUtc)).OrderBy(x => x.StartUtc).ToList();
            days.Add(new CalendarDay
            {
                DayOfMonth = PersianCalendarDayOfMonth(d),
                IsCurrentMonth = true,
                IsToday = d == PersianDateHelper.TodayInTimeZone(),
                IsFriday = d.DayOfWeek == DayOfWeek.Friday,
                JalaliDate = PersianDateHelper.ToJalaliString(d),
                Events = dayEvents,
            });
        }
        ViewData["WeekStartJalali"] = PersianDateHelper.ToJalaliString(weekStart);
        ViewData["WeekEndJalali"] = PersianDateHelper.ToJalaliString(weekStart.AddDays(6));
        return View(days);
    }

    private static int PersianCalendarDayOfMonth(DateTime d) =>
        new System.Globalization.PersianCalendar().GetDayOfMonth(d);

    private static string TimePart(DateTime utc) => PersianDateHelper.ToJalaliDateTimeString(utc).Split(" - ")[1];

    private static string MonthNameFa(int month) => month switch
    {
        1 => "فروردین", 2 => "اردیبهشت", 3 => "خرداد", 4 => "تیر", 5 => "مرداد", 6 => "شهریور",
        7 => "مهر", 8 => "آبان", 9 => "آذر", 10 => "دی", 11 => "بهمن", 12 => "اسفند",
        _ => month.ToString(),
    };
    /// <summary>نمای روزانهٔ رویدادها.</summary>
    [HttpGet]
    public async Task<IActionResult> Day(string date)
    {
        if (!PersianDateHelper.TryParseJalali(date, out var day)) return NotFound("تاریخ شمسی نامعتبر است.");
        day = day.Date;
        var (startUtc, endUtc) = UtcRange(day, day.AddDays(1));
        var events = await db.SchoolCalendarEvents.IgnoreQueryFilters()
            .Where(e => e.SchoolId == SchoolId && !e.IsDeleted && e.Status == CalendarEventStatus.Planned
                        && e.StartUtc <= endUtc && (e.EndUtc == null || e.EndUtc >= startUtc))
            .OrderBy(e => e.StartUtc).ToListAsync();
        var rows = events.Where(e => CalendarRules.IsVisibleTo(e, ActiveRole) && CategoryVisibleForRole(e.Category))
            .SelectMany(e => CalendarRules.ExpandOccurrences(e, startUtc, endUtc.AddTicks(-1))
                .Select(o => new CalendarEventRow
                {
                    Id = e.Id, Title = e.Title, CategoryFa = CalendarRules.ToFa(e.Category),
                    Color = e.ColorHex ?? CalendarRules.DefaultColor(e.Category),
                    StartUtc = o, Location = e.Location, IsAuto = e.Source != CalendarEventSource.Manual,
                    LinkUrl = BuildEventLink(e),
                    TimeFa = PersianDateHelper.ToJalaliDateTimeString(o),
                }))
            .DistinctBy(x => (x.Id, x.StartUtc)).OrderBy(x => x.StartUtc).ToList();
        ViewData["DayJalali"] = PersianDateHelper.ToJalaliString(day);

        // OR-06.1 TASK 02: برنامهٔ مؤثر روز (ساعت‌بندی/استثناها) از همان IBellScheduleService
        var engineDay = ((int)day.DayOfWeek + 1) % 7; // شنبه=۰ … جمعه=۶
        var dayPattern = await bellSchedule.GetDayPatternAsync(SchoolId, null, engineDay, day);
        ViewData["DayIsHoliday"] = dayPattern.IsHoliday;
        ViewData["DayOverrideTitle"] = dayPattern.OverrideTitleFa;
        var bellLines = dayPattern.Rows
            .OrderBy(r => r.StartTime)
            .Select(r => $"{r.StartTime.Hours:00}:{r.StartTime.Minutes:00}–{r.EndTime.Hours:00}:{r.EndTime.Minutes:00} — {r.Title} ({BellPeriodKindFa.ToFa(r.Kind)})")
            .ToList();
        ViewData["DayBells"] = bellLines;
        ViewData["DayHasBells"] = bellLines.Count > 0;
        return View(rows);
    }

    /// <summary>فهرست رویدادهای پیش‌رو.</summary>
    [HttpGet]
    public async Task<IActionResult> List(int days = 30)
    {
        var from = PersianDateHelper.TodayInTimeZone();
        var (startUtc, endUtc) = UtcRange(from, from.AddDays(Math.Clamp(days, 1, 365)));
        var events = await db.SchoolCalendarEvents.IgnoreQueryFilters()
            .Where(e => e.SchoolId == SchoolId && !e.IsDeleted && e.Status == CalendarEventStatus.Planned
                        && e.StartUtc >= startUtc && e.StartUtc <= endUtc)
            .OrderBy(e => e.StartUtc).ToListAsync();
        var rows = events.Where(e => CalendarRules.IsVisibleTo(e, ActiveRole) && CategoryVisibleForRole(e.Category))
            .SelectMany(e => CalendarRules.ExpandOccurrences(e, startUtc, endUtc)
                .Select(o => new CalendarEventRow
                {
                    Id = e.Id, Title = e.Title, CategoryFa = CalendarRules.ToFa(e.Category),
                    Color = e.ColorHex ?? CalendarRules.DefaultColor(e.Category),
                    StartUtc = o, Location = e.Location, IsAuto = e.Source != CalendarEventSource.Manual,
                    LinkUrl = BuildEventLink(e),
                    TimeFa = PersianDateHelper.ToJalaliDateTimeString(o),
                }))
            .DistinctBy(x => (x.Id, x.StartUtc)).OrderBy(x => x.StartUtc).Take(100).ToList();
        return View(rows);
    }

    // ===================== مدیریت رویداد =====================

    public sealed class EventForm
    {
        public string Title { get; set; } = string.Empty;
        public CalendarEventCategory Category { get; set; } = CalendarEventCategory.Custom;
        public string? Description { get; set; }
        public string StartJalali { get; set; } = string.Empty;
        public string? StartTime { get; set; }
        public string? Location { get; set; }
        public string? Organizer { get; set; }
        public string Audience { get; set; } = "All";
    }

    [HttpPost]
    [HasPermission(Permissions.CalendarManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateEvent(EventForm form)
    {
        if (string.IsNullOrWhiteSpace(form.Title) || !PersianDateHelper.TryParseJalali(form.StartJalali, out var startDay))
        {
            TempData["Error"] = "عنوان و تاریخ شروع شمسی معتبر الزامی است.";
            return RedirectToAction(nameof(Index));
        }
        var startUtc = PersianDateHelper.JalaliToUtc(startDay);
        if (form.StartTime is { Length: > 0 } t && TimeSpan.TryParse(t, out var ts)) startUtc = startUtc.Add(ts);
        db.SchoolCalendarEvents.Add(new SchoolCalendarEvent
        {
            SchoolId = SchoolId!.Value,
            Title = form.Title.Trim(),
            Category = form.Category,
            Description = form.Description,
            StartUtc = startUtc,
            EndUtc = startUtc.AddHours(1),
            Location = form.Location,
            Organizer = form.Organizer,
            AudienceCsv = form.Audience == "All" ? string.Empty : form.Audience,
            ColorHex = CalendarRules.DefaultColor(form.Category),
            Status = CalendarEventStatus.Planned,
            Source = CalendarEventSource.Manual,
            CreatedByUserId = UserId,
        });
        await db.SaveChangesAsync();
        await audit.LogAsync(nameof(SchoolCalendarEvent), "", AuditAction.Create, summaryFa: $"رویداد «{form.Title}» ایجاد شد.");
        TempData["Success"] = "رویداد ثبت شد.";
        return RedirectToAction(nameof(Index), new { jy = Cal.GetYear(startDay), jm = Cal.GetMonth(startDay) });
    }

    [HttpPost]
    [HasPermission(Permissions.CalendarManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelEvent(Guid id)
    {
        var e = await db.SchoolCalendarEvents.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == SchoolId && !x.IsDeleted);
        if (e is null) return NotFound();
        if (e.Source != CalendarEventSource.Manual)
        {
            TempData["Error"] = "رویدادهای خودکار از ماژول اصلی مدیریت می‌شوند (لغو از همان‌جا).";
            return RedirectToAction(nameof(Index));
        }
        e.Status = CalendarEventStatus.Cancelled;
        await db.SaveChangesAsync();
        TempData["Success"] = "رویداد لغو شد.";
        return RedirectToAction(nameof(Index));
    }
}
