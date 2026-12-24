using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;

namespace SchoolYar.Web.Controllers;

/// <summary>
/// OR-08.2 TASK 01 — میز کار مشاور مدرسه: درخواست‌های تخصیص‌یافته، پرونده‌های فعال،
/// جلسات امروز/آینده، پیگیری‌های باز و معوق، پرونده‌های خاتمه‌یافته، تقویم کاری و جستجو/فیلتر.
/// دسترسی: نقش Counselor (فقط پرونده‌های تخصیص‌یافته به خودش) — سیاست پیش‌فرض عدم دسترسی.
/// </summary>
[Authorize]
public class CounselorController(
    SchoolYarDbContext db,
    IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private string ActiveRole => User.FindFirst("active_role")?.Value ?? "";

    /// <summary>این کنترلر فقط برای نقش مشاور است (نه مدیر/معلم/والد/دانش‌آموز) — پیش‌فرض عدم دسترسی.</summary>
    private bool IsCounselor() => ActiveRole == AppRoles.Counselor;

    /// <summary>StaffMember مرتبط با حساب مشاور جاری (تخصیص پرونده‌ها بر مبنای همین شناسه است).</summary>
    private async Task<StaffMember?> MyStaffAsync()
    {
        var uid = UserId;
        if (uid is null) return null;
        return await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == uid && !s.IsDeleted && s.IsActive);
    }

    /// <summary>پرونده فقط وقتی برای مشاور جاری قابل دسترسی است که CounselorStaffId آن برابر staff جاری باشد (سیاست پیش‌فرض: عدم دسترسی).</summary>
    private async Task<(CounselingCase? Case, StaffMember? Staff)> MyCaseAsync(Guid id)
    {
        var staff = await MyStaffAsync();
        if (staff is null) return (null, null);
        var c = await db.CounselingCases.IgnoreQueryFilters()
            .Include(x => x.Student).ThenInclude(s => s!.Classroom)
            .Include(x => x.Referral)
            .Include(x => x.CounselorStaff)
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == SchoolId && !x.IsDeleted && x.CounselorStaffId == staff.Id);
        return (c, staff);
    }

    /// <summary>
    /// OR-08.2 TASK 01: پنل مشاور — کارت‌های آماری واقعی و قابل کلیک + جستجو/فیلتر + فهرست‌ها.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Index(string? search, string? status, string? filter)
    {
        if (!IsCounselor()) return Forbid();
        var sid = SchoolId;
        var staff = await MyStaffAsync();
        if (sid is null || staff is null)
        {
            ViewData["NoStaff"] = true;
            ViewData["Title"] = "میز کار مشاور";
            return View();
        }
        var now = DateTime.UtcNow;
        var todayLocal = PersianDateHelper.TodayInTimeZone();
        var dayStartUtc = PersianDateHelper.JalaliToUtc(todayLocal);
        var dayEndUtc = dayStartUtc.AddDays(1);

        var referrals = await db.CounselingReferrals.IgnoreQueryFilters().AsNoTracking()
            .Include(r => r.Student)
            .Where(r => r.SchoolId == sid && !r.IsDeleted && r.AssignedCounselorStaffId == staff.Id
                        && (r.Status == CounselingReferralStatus.Assigned
                            || r.Status == CounselingReferralStatus.AcceptedByCounselor))
            .OrderByDescending(r => r.AssignedAtUtc)
            .ToListAsync();

        var casesRaw = await db.CounselingCases.IgnoreQueryFilters().AsNoTracking()
            .Include(c => c.Student).ThenInclude(s => s!.Classroom)
            .Where(c => c.SchoolId == sid && !c.IsDeleted && c.CounselorStaffId == staff.Id)
            .OrderByDescending(c => c.OpenedAtUtc)
            .ToListAsync();

        var sessionsRaw = await db.CounselingSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && !s.IsDeleted && s.CounselorStaffId == staff.Id
                        && s.Status == CounselingSessionStatus.Scheduled)
            .ToListAsync();

        var todaySessions = sessionsRaw.Where(s => s.ScheduledStartUtc is DateTime st && st >= dayStartUtc && st < dayEndUtc)
            .OrderBy(s => s.ScheduledStartUtc).ToList();
        var upcomingSessions = sessionsRaw.Where(s => s.ScheduledStartUtc is DateTime st && st >= now && st >= dayEndUtc)
            .OrderBy(s => s.ScheduledStartUtc).Take(10).ToList();

        var stats = new Stats
        {
            AssignedReferrals = referrals.Count,
            ActiveCases = casesRaw.Count(c => c.Status == CounselingCaseStatus.Active),
            ClosedCases = casesRaw.Count(c => c.Status == CounselingCaseStatus.Closed),
            TodaySessions = todaySessions.Count,
            UpcomingSessions = upcomingSessions.Count,
        };

        var casesQuery = casesRaw.AsEnumerable();
        if (string.Equals(filter, "active", StringComparison.OrdinalIgnoreCase))
            casesQuery = casesQuery.Where(c => c.Status == CounselingCaseStatus.Active);
        else if (string.Equals(filter, "closed", StringComparison.OrdinalIgnoreCase))
            casesQuery = casesQuery.Where(c => c.Status == CounselingCaseStatus.Closed);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            casesQuery = casesQuery.Where(c => c.TitleFa.Contains(s) || c.CaseNumber.Contains(s)
                || (c.Student is not null && ((c.Student.FirstName + " " + c.Student.LastName).Contains(s))));
        }
        var cases = casesQuery.Select(c =>
        {
            var next = sessionsRaw.Where(s => s.CaseId == c.Id && s.ScheduledStartUtc >= now)
                .OrderBy(s => s.ScheduledStartUtc).Select(s => s.ScheduledStartUtc).FirstOrDefault();
            return new CaseRow
            {
                Id = c.Id, CaseNumber = c.CaseNumber, TitleFa = c.TitleFa,
                StudentName = c.Student is null ? "—" : c.Student.FirstName + " " + c.Student.LastName,
                ClassroomName = c.Student?.Classroom?.Name ?? "—",
                Category = c.Category, CategoryFa = CounselingReferral.CategoryFa(c.Category),
                Status = c.Status, StatusFa = CounselingCase.StatusFa(c.Status), Badge = CounselingCase.BadgeClass(c.Status),
                OpenedAtUtc = c.OpenedAtUtc,
                OpenedAtFa = PersianDateHelper.ToJalaliDateTimeString(c.OpenedAtUtc),
                NextSessionUtc = next,
                NextSessionFa = next is DateTime nx ? PersianDateHelper.ToJalaliDateTimeString(nx) : null,
            };
        }).ToList();

        ViewData["Referrals"] = referrals.Select(r => new ReferralRow
        {
            Id = r.Id, ReferenceNumber = r.ReferenceNumber, TitleFa = r.TitleFa,
            StudentName = r.Student is null ? "—" : r.Student.FirstName + " " + r.Student.LastName,
            RequesterRoleFa = CounselingReferral.RequesterRoleFa(r.RequestedByRole),
            Category = r.Category, CategoryFa = CounselingReferral.CategoryFa(r.Category),
            Priority = r.Priority, PriorityFa = CounselingReferral.PriorityFa(r.Priority),
            Status = r.Status, StatusFa = CounselingReferral.ToFa(r.Status), Badge = CounselingReferral.BadgeClass(r.Status),
            RequestedAtFa = PersianDateHelper.ToJalaliDateTimeString(r.RequestedAtUtc),
            ReturnReasonFa = r.ReturnReasonFa,
        }).ToList();
        ViewData["Cases"] = cases;
        ViewData["Stats"] = stats;
        ViewData["Filter"] = filter ?? "";
        ViewData["Search"] = search ?? "";
        ViewData["TodaySessionList"] = todaySessions.Select(s => new { CaseId = s.CaseId, Start = s.ScheduledStartUtc is DateTime t ? PersianDateHelper.ToJalaliDateTimeString(t) : "—" }).ToList();
        ViewData["UpcomingSessionList"] = upcomingSessions.Select(s => new { CaseId = s.CaseId, Start = s.ScheduledStartUtc is DateTime t ? PersianDateHelper.ToJalaliDateTimeString(t) : "—" }).ToList();
        ViewData["Title"] = "میز کار مشاور";
        return View();
    }

    /// <summary>OR-08.2 TASK 02: فهرست ارجاع‌های تخصیص‌یافته به این مشاور (وضعیت‌های در گردش).</summary>
    [HttpGet]
    public async Task<IActionResult> Referrals(string? status)
    {
        if (!IsCounselor()) return Forbid();
        var sid = SchoolId;
        var staff = await MyStaffAsync();
        if (sid is null || staff is null) { TempData["Error"] = "حساب شما به پروندهٔ کارمندی مشاور متصل نیست."; return RedirectToAction(nameof(Index)); }
        var raw = await db.CounselingReferrals.IgnoreQueryFilters().AsNoTracking()
            .Include(r => r.Student)
            .Where(r => r.SchoolId == sid && !r.IsDeleted && r.AssignedCounselorStaffId == staff.Id)
            .OrderByDescending(r => r.AssignedAtUtc).ToListAsync();
        if (Enum.TryParse<CounselingReferralStatus>(status, out var st)) raw = raw.Where(r => r.Status == st).ToList();
        ViewData["Referrals"] = raw.Select(r => new ReferralRow
        {
            Id = r.Id, ReferenceNumber = r.ReferenceNumber, TitleFa = r.TitleFa,
            StudentName = r.Student is null ? "—" : r.Student.FirstName + " " + r.Student.LastName,
            RequesterRoleFa = CounselingReferral.RequesterRoleFa(r.RequestedByRole),
            Category = r.Category, CategoryFa = CounselingReferral.CategoryFa(r.Category),
            Priority = r.Priority, PriorityFa = CounselingReferral.PriorityFa(r.Priority),
            Status = r.Status, StatusFa = CounselingReferral.ToFa(r.Status), Badge = CounselingReferral.BadgeClass(r.Status),
            RequestedAtFa = PersianDateHelper.ToJalaliDateTimeString(r.RequestedAtUtc),
            ReturnReasonFa = r.ReturnReasonFa,
        }).ToList();
        ViewData["Status"] = status ?? "";
        ViewData["Title"] = "ارجاع‌های تخصیص‌یافته";
        return View();
    }

    /// <summary>OR-08.2 TASK 02: جزئیات یک ارجاع تخصیص‌یافته به همین مشاور + گردش کار.</summary>
    [HttpGet]
    public async Task<IActionResult> ReferralDetails(Guid id)
    {
        if (!IsCounselor()) return Forbid();
        var sid = SchoolId;
        var staff = await MyStaffAsync();
        if (sid is null || staff is null) return Forbid();
        var r = await db.CounselingReferrals.IgnoreQueryFilters().AsNoTracking()
            .Include(x => x.Student).ThenInclude(s => s!.Classroom)
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == sid && !x.IsDeleted && x.AssignedCounselorStaffId == staff.Id);
        if (r is null) return NotFound(); // عدم دسترسی = NotFound (بدون افشای وجود ارجاع دیگران)
        var existingCase = await db.CounselingCases.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.ReferralId == r.Id && !c.IsDeleted);
        ViewData["Referral"] = r;
        ViewData["ExistingCase"] = existingCase;
        ViewData["Title"] = "جزئیات ارجاع";
        return View();
    }

    /// <summary>OR-08.2 TASK 02: پذیرش ارجاع تخصیص‌یافته (Assigned → AcceptedByCounselor).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AcceptReferral(Guid id)
    {
        if (!IsCounselor()) return Forbid();
        var staff = await MyStaffAsync();
        var r = await db.CounselingReferrals.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == SchoolId && !x.IsDeleted && x.AssignedCounselorStaffId == staff!.Id);
        if (r is null) return NotFound();
        if (r.Status != CounselingReferralStatus.Assigned)
        {
            TempData["Error"] = "این ارجاع در وضعیت قابل پذیرش نیست.";
            return RedirectToAction(nameof(ReferralDetails), new { id });
        }
        r.Status = CounselingReferralStatus.AcceptedByCounselor;
        r.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(CounselingReferral), r.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"پذیرش ارجاع مشاوره «{r.ReferenceNumber}» توسط مشاور.", schoolId: SchoolId);
        TempData["Success"] = "ارجاع پذیرفته شد؛ اکنون می‌توانید پروندهٔ مشاوره را تشکیل دهید.";
        return RedirectToAction(nameof(ReferralDetails), new { id });
    }

    /// <summary>OR-08.2 TASK 02: برگشت ارجاع برای تکمیل اطلاعات با ذکر دلیل (الزامی).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReturnReferral(Guid id, string? reasonFa)
    {
        if (!IsCounselor()) return Forbid();
        var staff = await MyStaffAsync();
        var r = await db.CounselingReferrals.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == SchoolId && !x.IsDeleted && x.AssignedCounselorStaffId == staff!.Id);
        if (r is null) return NotFound();
        if (r.Status != CounselingReferralStatus.Assigned && r.Status != CounselingReferralStatus.AcceptedByCounselor)
        {
            TempData["Error"] = "این ارجاع در وضعیت قابل برگشت نیست.";
            return RedirectToAction(nameof(ReferralDetails), new { id });
        }
        if (string.IsNullOrWhiteSpace(reasonFa))
        {
            TempData["Error"] = "برای برگشت ارجاع، ذکر دلیل الزامی است.";
            return RedirectToAction(nameof(ReferralDetails), new { id });
        }
        var before = r.Status;
        r.Status = CounselingReferralStatus.ReturnedForInfo;
        r.ReturnReasonFa = reasonFa.Trim();
        r.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(CounselingReferral), r.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"برگشت ارجاع «{r.ReferenceNumber}» توسط مشاور برای تکمیل اطلاعات — وضعیت: {CounselingReferral.ToFa(before)} → {CounselingReferral.ToFa(r.Status)} — دلیل: {r.ReturnReasonFa}",
            schoolId: SchoolId);
        TempData["Success"] = "ارجاع برای تکمیل اطلاعات به درخواست‌کننده برگشت داده شد.";
        return RedirectToAction(nameof(ReferralDetails), new { id });
    }

    /// <summary>
    /// OR-08.2 TASK 03: تشکیل پروندهٔ مشاوره از ارجاع پذیرفته‌شده (AcceptedByCounselor).
    /// جلوگیری از تشکیل پروندهٔ تکراری برای یک ارجاع (ایندکس یکتای ReferralId + بررسی صریح).
    /// شمارهٔ یکتای پرونده: CN-{year}-{seq}.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCase(Guid referralId, string? titleFa = null)
    {
        if (!IsCounselor()) return Forbid();
        var sid = SchoolId;
        var staff = await MyStaffAsync();
        if (sid is null || staff is null) return Forbid();
        var r = await db.CounselingReferrals.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == referralId && x.SchoolId == sid && !x.IsDeleted && x.AssignedCounselorStaffId == staff.Id);
        if (r is null) return NotFound();
        if (r.Status != CounselingReferralStatus.AcceptedByCounselor)
        {
            TempData["Error"] = "پرونده فقط از ارجاع پذیرفته‌شده توسط مشاور تشکیل می‌شود.";
            return RedirectToAction(nameof(ReferralDetails), new { id = referralId });
        }
        // جلوگیری از پروندهٔ تکراری برای همان ارجاع
        var exists = await db.CounselingCases.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.ReferralId == referralId && !c.IsDeleted);
        if (exists is not null)
        {
            TempData["Error"] = "برای این ارجاع قبلاً پرونده تشکیل شده است (پروندهٔ تکراری مجاز نیست).";
            return RedirectToAction(nameof(CaseDetails), new { id = exists.Id });
        }
        // شمارهٔ یکتا برای پرونده
        var yearCode = (await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
            .Where(y => y.Id == r.AcademicYearId).Select(y => y.Title).FirstOrDefaultAsync()) ?? "—";
        var seq = (await db.CounselingCases.IgnoreQueryFilters().AsNoTracking().CountAsync(c => c.SchoolId == sid)) + 1;
        var caseNumber = $"CN-{seq:D4}";
        while (await db.CounselingCases.IgnoreQueryFilters().AnyAsync(c => c.SchoolId == sid && c.CaseNumber == caseNumber))
            caseNumber = $"CN-{++seq:D4}";

        var entity = new CounselingCase
        {
            SchoolId = sid.Value,
            AcademicYearId = r.AcademicYearId,
            StudentId = r.StudentId,
            ReferralId = r.Id,
            CounselorStaffId = staff.Id,
            CaseNumber = caseNumber,
            TitleFa = string.IsNullOrWhiteSpace(titleFa) ? r.TitleFa : titleFa.Trim(),
            Category = r.Category,
            Status = CounselingCaseStatus.Active,
            OpenedAtUtc = DateTime.UtcNow,
            OpenedByUserId = UserId,
        };
        db.CounselingCases.Add(entity);
        r.Status = CounselingReferralStatus.CaseOpened;
        r.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(CounselingCase), entity.Id.ToString(), AuditAction.Create,
            summaryFa: $"تشکیل پروندهٔ مشاوره «{entity.CaseNumber}» از ارجاع «{r.ReferenceNumber}» — دوره/سال: {yearCode}.",
            schoolId: sid);
        TempData["Success"] = $"پروندهٔ مشاوره «{entity.CaseNumber}» تشکیل شد.";
        return RedirectToAction(nameof(CaseDetails), new { id = entity.Id });
    }

    /// <summary>OR-08.2 TASK 03: صفحهٔ جزئیات پرونده (تب‌بندی: خلاصه، اهداف حمایتی، جلسات، توصیه‌های منتشرشده، یادداشت محرمانه، تاریخچه). فقط مشاور مسئول.</summary>
    [HttpGet]
    public async Task<IActionResult> CaseDetails(Guid id, string? tab = null)
    {
        if (!IsCounselor()) return Forbid();
        var (c, staff) = await MyCaseAsync(id);
        if (c is null || staff is null) return NotFound(); // عدم دسترسی = NotFound

        var sessions = await db.CounselingSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.CaseId == id && s.SchoolId == SchoolId && !s.IsDeleted)
            .OrderByDescending(s => s.ScheduledStartUtc).ToListAsync();
        var recs = await db.CounselingRecommendations.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.CaseId == id && r.SchoolId == SchoolId && !r.IsDeleted)
            .OrderByDescending(r => r.PublishedAtUtc).ToListAsync();
        var logs = await db.AuditLogs.IgnoreQueryFilters().AsNoTracking()
            .Where(l => (l.EntityType == nameof(CounselingCase) && l.EntityId == id.ToString())
                        || (l.EntityType == nameof(CounselingSession) && sessions.Select(s => s.Id.ToString()).Contains(l.EntityId))
                        || (l.EntityType == nameof(CounselingRecommendation) && recs.Select(r => r.Id.ToString()).Contains(l.EntityId)))
            .OrderBy(l => l.OccurredAt).ToListAsync();

        ViewData["Case"] = c;
        ViewData["Sessions"] = sessions;
        ViewData["Recommendations"] = recs;
        ViewData["Logs"] = logs;
        ViewData["Tab"] = string.IsNullOrWhiteSpace(tab) ? "summary" : tab;
        ViewData["Title"] = $"پروندهٔ {c.CaseNumber}";
        return View();
    }

    /// <summary>OR-08.2 TASK 03/06: ذخیرهٔ اهداف حمایتی و خلاصهٔ قابل‌اشتراک پرونده (توسط مشاور مسئول).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateCase(Guid id, string? supportGoalsFa, string? sharedSummaryFa)
    {
        if (!IsCounselor()) return Forbid();
        var (c, _) = await MyCaseAsync(id);
        if (c is null) return NotFound();
        c.SupportGoalsFa = string.IsNullOrWhiteSpace(supportGoalsFa) ? c.SupportGoalsFa : supportGoalsFa.Trim();
        c.SharedSummaryFa = string.IsNullOrWhiteSpace(sharedSummaryFa) ? c.SharedSummaryFa : sharedSummaryFa.Trim();
        c.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(CounselingCase), c.Id.ToString(), AuditAction.Update,
            summaryFa: $"به‌روزرسانی اهداف حمایتی/خلاصهٔ قابل‌اشتراک پروندهٔ «{c.CaseNumber}».", schoolId: SchoolId);
        TempData["Success"] = "اهداف حمایتی پرونده به‌روزرسانی شد.";
        return RedirectToAction(nameof(CaseDetails), new { id, tab = "summary" });
    }

    public sealed class CaseRow
    {
        public Guid Id { get; set; }
        public string CaseNumber { get; set; } = string.Empty;
        public string TitleFa { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string ClassroomName { get; set; } = "—";
        public CounselingCategory Category { get; set; }
        public string CategoryFa { get; set; } = string.Empty;
        public CounselingCaseStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public string Badge { get; set; } = string.Empty;
        public DateTime OpenedAtUtc { get; set; }
        public string OpenedAtFa { get; set; } = string.Empty;
        public DateTime? NextSessionUtc { get; set; }
        public string? NextSessionFa { get; set; }
    }

    public sealed class ReferralRow
    {
        public Guid Id { get; set; }
        public string ReferenceNumber { get; set; } = string.Empty;
        public string TitleFa { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string RequesterRoleFa { get; set; } = string.Empty;
        public CounselingCategory Category { get; set; }
        public string CategoryFa { get; set; } = string.Empty;
        public CounselingPriority Priority { get; set; }
        public string PriorityFa { get; set; } = string.Empty;
        public CounselingReferralStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public string Badge { get; set; } = string.Empty;
        public string RequestedAtFa { get; set; } = string.Empty;
        public string? ReturnReasonFa { get; set; }
    }

    public sealed class Stats
    {
        public int AssignedReferrals { get; set; }
        public int ActiveCases { get; set; }
        public int TodaySessions { get; set; }
        public int UpcomingSessions { get; set; }
        public int ClosedCases { get; set; }
    }
}
