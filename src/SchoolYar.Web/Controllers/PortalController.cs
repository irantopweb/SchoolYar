using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Services;
using SchoolYar.Web.ViewModels;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Web.Security;
using SchoolYar.Web.Services;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class PortalController(SchoolYarDbContext db, IBellScheduleService bellSchedule) : Controller
{
    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    /// <summary>پروفایل کارمندی کاربر جاری (در محدودهٔ مدرسهٔ کاربر، فقط فعال).</summary>
    private async Task<StaffMember?> GetStaffAsync()
    {
        var uid = UserId;
        if (uid is null) return null;
        var query = db.StaffMembers.AsNoTracking().Where(s => s.UserId == uid && s.IsActive);
        var sid = SchoolId;
        if (sid is not null) query = query.Where(s => s.SchoolId == sid);
        return await query.FirstOrDefaultAsync();
    }

    /// <summary>داشبورد معلم (Phase 3.1): کلاس‌های امروز، کلاس بعدی، تکالیف منتظر تصحیح،
    /// کلاس‌های مجازی، دانش‌آموزان من، اعلان‌ها و تقویم.</summary>
    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Dashboard()
    {
        var staff = await GetStaffAsync();
        ViewData["TeacherName"] = staff is null ? null : staff.FirstName + " " + staff.LastName;
        if (staff is null) return View();

        var today = PersianDateHelper.TodayInTimeZone();
        int engineDay = ((int)today.DayOfWeek + 1) % 7;
        // OR-06 TASK 03/04: زنگ جاری/بعدی از ساعت‌بندی واقعی مدرسه (بدون عدد ثابت ۷ صبح یا ۹۰ دقیقه)
        var bell = await bellSchedule.GetNowAsync(SchoolId, null, engineDay, today);
        int currentPeriod = bell.CurrentPeriod ?? -1;

        var todaySlots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staff.Id && s.DayOfWeek == engineDay)
            .OrderBy(s => s.PeriodIndex)
            .Select(s => new TodaySlotRow { PeriodIndex = s.PeriodIndex, Subject = s.Subject!.Name, Classroom = s.Classroom!.Name })
            .ToListAsync();
        var nextSlot = currentPeriod > 0
            ? todaySlots.FirstOrDefault(s => s.PeriodIndex > currentPeriod)
            : (bell.NextPeriod is int np ? todaySlots.FirstOrDefault(s => s.PeriodIndex >= np) : null);

        // تکالیف منتظر تصحیح (تکالیف من با وضعیت Published/Closed و پاسخ‌های تحویل‌شدهٔ تصحیح‌نشده)
        var pendingGrading = await (from sub in db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
                                    join hw in db.Homeworks.IgnoreQueryFilters().AsNoTracking() on sub.HomeworkId equals hw.Id
                                    where hw.CreatedByUserId == staff.UserId && !hw.IsDeleted && !sub.IsDeleted
                                          && (sub.Status == SubmissionStatus.Submitted || sub.Status == SubmissionStatus.Late || sub.Status == SubmissionStatus.UnderReview)
                                    select new PendingGradingRow { HomeworkId = hw.Id, Title = hw.Title }).ToListAsync();

        var mySessions = await db.VirtualClassSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.TeacherStaffId == staff.Id && !v.IsDeleted
                        && (v.Status == VirtualSessionStatus.Scheduled || v.Status == VirtualSessionStatus.WaitingForTeacher || v.Status == VirtualSessionStatus.Live))
            .OrderBy(v => v.ScheduledStartUtc).Take(5)
            .Select(v => new TeacherSessionRow { Id = v.Id, Title = v.Title ?? v.Classroom!.Name, ScheduledStartUtc = v.ScheduledStartUtc, StatusFa = VirtualClassServer.ToFa(v.Status) })
            .ToListAsync();

        var myClassroomIds = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TeacherStaffId == staff.Id).Select(s => s.ClassroomId).Distinct().ToListAsync();
        var myStudentCount = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(s => s.ClassroomId != null && myClassroomIds.Contains(s.ClassroomId.Value) && s.Status == StudentStatus.Active && !s.IsDeleted);

        var notifications = await db.Messages.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.RecipientUserId == staff.UserId)
            .OrderByDescending(m => m.CreatedAt).Take(5)
            .Select(m => new TeacherNotificationRow { Title = m.Title, Body = m.Body, CreatedAt = m.CreatedAt, LinkUrl = m.LinkUrl, TypeFa = MessageTypeFa.ToFa(m.Type) })
            .ToListAsync();

        ViewData["TodaySlots"] = todaySlots;
        ViewData["NextSlot"] = nextSlot;
        ViewData["PendingGrading"] = pendingGrading;
        ViewData["MySessions"] = mySessions;
        ViewData["MyStudentCount"] = myStudentCount;
        ViewData["Notifications"] = notifications;
        ViewData["TodayFa"] = PersianDateHelper.ToJalaliString(today);
        return View();
    }

    public sealed class TodaySlotRow
    {
        public int PeriodIndex { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string Classroom { get; set; } = string.Empty;
    }

    public sealed class PendingGradingRow
    {
        public Guid HomeworkId { get; set; }
        public string Title { get; set; } = string.Empty;
    }

    public sealed class TeacherSessionRow
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public DateTime ScheduledStartUtc { get; set; }
        public string StatusFa { get; set; } = string.Empty;
    }

    public sealed class TeacherNotificationRow
    {
        public string Title { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public string? LinkUrl { get; set; }
        public string TypeFa { get; set; } = string.Empty;
    }

    /// <summary>پنل معلم: برنامه هفتگی تدریس و کلاس‌های من (از طریق لینک StaffMember.UserId).</summary>
    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Index()
    {
        var staff = await GetStaffAsync();
        ViewData["TeacherName"] = staff is null ? null : staff.FirstName + " " + staff.LastName;

        var model = new PortalIndexViewModel();
        if (staff is not null)
        {
            var slots = await db.ScheduleSlots.AsNoTracking()
                .Where(s => s.TeacherStaffId == staff.Id)
                .Include(s => s.Subject).Include(s => s.Classroom)
                .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodIndex)
                .ToListAsync();
            model.Slots = slots;
            // تجمیع با کلید اسکالر (ClassroomId)؛Distinct روی موجودیت‌های EF بدون tracking
            // به‌خاطر تساوی مرجعی هر زنگ را کلاس یکتا جا می‌زد (باگ تکرار لینک رستری).
            model.Classes = slots
                .Where(s => s.Classroom is not null)
                .GroupBy(s => s.Classroom!.Id)
                .Select(g => new PortalClassGroup
                {
                    ClassroomId = g.Key,
                    ClassName = g.First().Classroom!.Name,
                    SubjectNames = g.Select(s => s.Subject?.Name)
                        .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList()!,
                    SlotCount = g.Count(),
                })
                .OrderBy(g => g.ClassName, StringComparer.Ordinal)
                .ToList();
        }
        return View(model);
    }

    /// <summary>فهرست دانش‌آموزان کلاس: فقط کلاس‌هایی که معلم واقعاً آن‌ها را تدریس می‌کند.</summary>
    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Roster(Guid classroomId)
    {
        var staff = await GetStaffAsync();
        if (staff is null) return NotFound();
        var teaches = await db.ScheduleSlots.AsNoTracking()
            .AnyAsync(s => s.TeacherStaffId == staff.Id && s.ClassroomId == classroomId);
        if (!teaches) return NotFound();
        var classroom = await db.Classrooms.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == classroomId && c.SchoolId == staff.SchoolId && c.IsActive);
        if (classroom is null) return NotFound();
        ViewData["ClassName"] = classroom.Name;
        var students = await db.Students.AsNoTracking()
            .Where(s => s.SchoolId == staff.SchoolId && s.ClassroomId == classroomId && s.Status == StudentStatus.Active)
            .OrderBy(s => s.FileNumber)
            .Select(s => new RosterRow { StudentId = s.Id, Name = s.FirstName + " " + s.LastName, FileNumber = s.FileNumber })
            .ToListAsync();
        var avgs = await (from sc in db.Scores.AsNoTracking()
                          join e in db.Exams.AsNoTracking() on sc.ExamId equals e.Id
                          join st in db.Students.AsNoTracking() on sc.StudentId equals st.Id
                          where st.SchoolId == staff.SchoolId && st.ClassroomId == classroomId
                          group new { sc.ScoreValue, e.MaxScore } by sc.StudentId into g
                          select new { StudentId = g.Key, Avg = Math.Round(g.Sum(x => x.MaxScore == 0 ? 0 : x.ScoreValue / x.MaxScore) / g.Count() * 20, 1) }).ToListAsync();
        foreach (var s in students) s.Average = avgs.FirstOrDefault(a => a.StudentId == s.StudentId)?.Avg ?? 0;
        return View(students);
    }
}