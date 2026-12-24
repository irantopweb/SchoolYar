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
    IAuditService auditService,
    ICalendarSyncService calendarSync) : Controller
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
        // OR-08.2 TASK 06: اقدامات پیگیری مشاوره (اختصاصی — نه FollowUps عمومی)
        ViewData["Actions"] = await db.CounselingActions.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.CaseId == id && a.SchoolId == SchoolId && !a.IsDeleted)
            .OrderBy(a => a.Status).ThenBy(a => a.DueAtUtc).ToListAsync();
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

    /// <summary>
    /// OR-08.2 TASK 04: بررسی تداخل زمانی جلسهٔ مشاور (جلسات زمان‌بندی‌شده هم‌پوشان همان مشاور).
    /// خروجی: پیام فارسی تداخل یا null.
    /// </summary>
    private async Task<string?> CounselorConflictAsync(Guid counselorStaffId, Guid? exceptSessionId, DateTime startUtc, DateTime endUtc)
    {
        var conflict = await db.CounselingSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.CounselorStaffId == counselorStaffId && s.SchoolId == SchoolId && !s.IsDeleted
                        && s.Status == CounselingSessionStatus.Scheduled
                        && (exceptSessionId == null || s.Id != exceptSessionId)
                        && s.ScheduledStartUtc != null && s.ScheduledEndUtc != null
                        && s.ScheduledStartUtc < endUtc && startUtc < s.ScheduledEndUtc)
            .Select(s => s.ScheduledStartUtc)
            .FirstOrDefaultAsync();
        return conflict is DateTime cf
            ? $"تداخل زمانی: مشاور در این بازه جلسهٔ دیگری دارد ({PersianDateHelper.ToJalaliDateTimeString(cf)})."
            : null;
    }

    /// <summary>OR-08.2 TASK 04: فرم تعیین جلسه برای یک پروندهٔ مشاور.</summary>
    [HttpGet]
    public async Task<IActionResult> CreateSession(Guid caseId)
    {
        if (!IsCounselor()) return Forbid();
        var (c, _) = await MyCaseAsync(caseId);
        if (c is null) return NotFound();
        ViewData["Case"] = c;
        ViewData["Title"] = "تعیین جلسهٔ مشاوره";
        return View();
    }

    /// <summary>OR-08.2 TASK 04: زمان‌بندی جلسهٔ مشاوره (تقویم با عنوان عمومی و مخاطب کادر؛ کنترل تداخل مشاور).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateSession(Guid caseId, string startJalali, string? startTime,
        int durationMinutes = 60, CounselingSessionMode mode = CounselingSessionMode.InPerson,
        CounselingSessionKind kind = CounselingSessionKind.Individual)
    {
        if (!IsCounselor()) return Forbid();
        var (c, _) = await MyCaseAsync(caseId);
        if (c is null) return NotFound();
        if (string.IsNullOrWhiteSpace(startJalali) || !PersianDateHelper.TryJalaliDateTimeToUtc(startJalali, startTime, out var startUtc))
        {
            TempData["Error"] = "زمان جلسه معتبر نیست؛ تاریخ شمسی مثل 1405/10/20 و ساعت 10:00 را وارد کنید.";
            return RedirectToAction(nameof(CreateSession), new { caseId });
        }
        if (startUtc <= DateTime.UtcNow)
        {
            TempData["Error"] = "زمان جلسه باید در آینده باشد.";
            return RedirectToAction(nameof(CreateSession), new { caseId });
        }
        if (durationMinutes < 15 || durationMinutes > 240) durationMinutes = 60;
        var endUtc = startUtc.AddMinutes(durationMinutes);
        var conflict = await CounselorConflictAsync(c.CounselorStaffId, null, startUtc, endUtc);
        if (conflict is not null) { TempData["Error"] = conflict; return RedirectToAction(nameof(CreateSession), new { caseId }); }

        var entity = new CounselingSession
        {
            SchoolId = c.SchoolId, CaseId = c.Id, CounselorStaffId = c.CounselorStaffId,
            ScheduledStartUtc = startUtc, ScheduledEndUtc = endUtc,
            Mode = mode, Kind = kind, Status = CounselingSessionStatus.Scheduled,
        };
        db.CounselingSessions.Add(entity);
        await db.SaveChangesAsync();
        var title = $"جلسهٔ مشاوره — {c.Student?.FirstName ?? "دانش‌آموز"} {c.Student?.LastName ?? ""}".Trim();
        await calendarSync.SyncCounselingSessionAsync(c.SchoolId, entity.Id, title, startUtc, endUtc, active: true);
        await auditService.LogAsync(nameof(CounselingSession), entity.Id.ToString(), AuditAction.Create,
            summaryFa: $"تعیین جلسهٔ مشاوره برای پروندهٔ «{c.CaseNumber}» در {PersianDateHelper.ToJalaliDateTimeString(startUtc)} (مدت {durationMinutes} دقیقه، {CounselingSession.ModeFa(mode)}/{CounselingSession.KindFa(kind)}).",
            schoolId: c.SchoolId);
        TempData["Success"] = "جلسهٔ مشاوره زمان‌بندی شد و در تقویم ثبت شد.";
        return RedirectToAction(nameof(CaseDetails), new { id = caseId, tab = "sessions" });
    }

    /// <summary>OR-08.2 TASK 04: تغییر زمان جلسه (همان رویداد تقویم به‌روزرسانی می‌شود؛ بدون رویداد تکراری؛ کنترل تداخل).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RescheduleSession(Guid id, string startJalali, string? startTime, int durationMinutes = 60)
    {
        if (!IsCounselor()) return Forbid();
        var staff = await MyStaffAsync();
        if (staff is null) return Forbid();
        var s = await db.CounselingSessions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == SchoolId && !x.IsDeleted && x.CounselorStaffId == staff.Id);
        if (s is null) return NotFound();
        if (s.Status != CounselingSessionStatus.Scheduled)
        {
            TempData["Error"] = "فقط جلسهٔ زمان‌بندی‌شده قابل تغییر زمان است.";
            return RedirectToAction(nameof(CaseDetails), new { id = s.CaseId, tab = "sessions" });
        }
        if (!PersianDateHelper.TryJalaliDateTimeToUtc(startJalali, startTime, out var startUtc) || startUtc <= DateTime.UtcNow)
        {
            TempData["Error"] = "زمان جدید معتبر نیست یا در گذشته است.";
            return RedirectToAction(nameof(CaseDetails), new { id = s.CaseId, tab = "sessions" });
        }
        if (durationMinutes < 15 || durationMinutes > 240) durationMinutes = 60;
        var endUtc = startUtc.AddMinutes(durationMinutes);
        var conflict = await CounselorConflictAsync(s.CounselorStaffId, s.Id, startUtc, endUtc);
        if (conflict is not null) { TempData["Error"] = conflict; return RedirectToAction(nameof(CaseDetails), new { id = s.CaseId, tab = "sessions" }); }
        s.ScheduledStartUtc = startUtc;
        s.ScheduledEndUtc = endUtc;
        s.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var c = await db.CounselingCases.IgnoreQueryFilters().AsNoTracking().Include(x => x.Student).FirstAsync(x => x.Id == s.CaseId);
        var title = $"جلسهٔ مشاوره — {c.Student?.FirstName ?? "دانش‌آموز"} {c.Student?.LastName ?? ""}".Trim();
        await calendarSync.SyncCounselingSessionAsync(s.SchoolId, s.Id, title, startUtc, endUtc, active: true);
        await auditService.LogAsync(nameof(CounselingSession), s.Id.ToString(), AuditAction.Update,
            summaryFa: $"تغییر زمان جلسهٔ مشاوره پروندهٔ «{c.CaseNumber}» به {PersianDateHelper.ToJalaliDateTimeString(startUtc)} — همان رویداد تقویم به‌روزرسانی شد (بدون تکرار).",
            schoolId: s.SchoolId);
        TempData["Success"] = "زمان جلسه تغییر کرد و تقویم به‌روزرسانی شد.";
        return RedirectToAction(nameof(CaseDetails), new { id = s.CaseId, tab = "sessions" });
    }

    /// <summary>OR-08.2 TASK 04: لغو جلسه با ذکر دلیل (الزامی) — رویداد تقویم هم لغو می‌شود.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelSession(Guid id, string? reasonFa)
    {
        if (!IsCounselor()) return Forbid();
        var staff = await MyStaffAsync();
        if (staff is null) return Forbid();
        var s = await db.CounselingSessions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == SchoolId && !x.IsDeleted && x.CounselorStaffId == staff.Id);
        if (s is null) return NotFound();
        if (s.Status != CounselingSessionStatus.Scheduled)
        {
            TempData["Error"] = "فقط جلسهٔ زمان‌بندی‌شده قابل لغو است.";
            return RedirectToAction(nameof(CaseDetails), new { id = s.CaseId, tab = "sessions" });
        }
        if (string.IsNullOrWhiteSpace(reasonFa))
        {
            TempData["Error"] = "برای لغو جلسه، ذکر دلیل الزامی است.";
            return RedirectToAction(nameof(CaseDetails), new { id = s.CaseId, tab = "sessions" });
        }
        s.Status = CounselingSessionStatus.Cancelled;
        s.CancelReasonFa = reasonFa.Trim();
        s.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await calendarSync.SyncCounselingSessionAsync(s.SchoolId, s.Id, "", null, null, active: false);
        await auditService.LogAsync(nameof(CounselingSession), s.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"لغو جلسهٔ مشاوره (پروندهٔ {s.CaseId}) — دلیل: {s.CancelReasonFa}.", schoolId: s.SchoolId);
        TempData["Success"] = "جلسه لغو شد و رویداد تقویم نیز لغو گردید.";
        return RedirectToAction(nameof(CaseDetails), new { id = s.CaseId, tab = "sessions" });
    }

    /// <summary>
    /// OR-08.2 TASK 04/05: ثبت برگزاری جلسهٔ مشاوره — حضور شرکت‌کنندگان، زمان واقعی، خلاصهٔ قابل‌اشتراک،
    /// یادداشت خصوصی محرمانه، توصیهٔ قابل‌اشتراک و جلسهٔ بعدی. (توصیهٔ قابل‌اشتراک در فیلد جداگانه و در فیلد
    /// «یادداشت محرمانه» ذخیره می‌شود؛ یادداشت محرمانه هرگز برای والد/دانش‌آموز/معلم نمایش داده نمی‌شود.)
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordSession(Guid id, bool counselorAttended = true, bool parentAttended = false,
        bool studentAttended = false, string? actualStartJalali = null, string? actualStartTime = null,
        string? actualEndJalali = null, string? actualEndTime = null,
        string? sessionSummaryFa = null, string? privateNoteFa = null, string? publicRecommendationFa = null,
        string? nextSessionJalali = null, string? nextSessionTime = null, string? nextSessionNoteFa = null)
    {
        if (!IsCounselor()) return Forbid();
        var staff = await MyStaffAsync();
        if (staff is null) return Forbid();
        var s = await db.CounselingSessions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == SchoolId && !x.IsDeleted && x.CounselorStaffId == staff.Id);
        if (s is null) return NotFound();
        if (s.Status != CounselingSessionStatus.Scheduled)
        {
            TempData["Error"] = "این جلسه قبلاً ثبت یا لغو شده است.";
            return RedirectToAction(nameof(CaseDetails), new { id = s.CaseId, tab = "sessions" });
        }
        if (string.IsNullOrWhiteSpace(sessionSummaryFa) && string.IsNullOrWhiteSpace(publicRecommendationFa) && string.IsNullOrWhiteSpace(privateNoteFa))
        {
            TempData["Error"] = "برای ثبت برگزاری جلسه، حداقل خلاصه، توصیه یا یادداشت جلسه را وارد کنید.";
            return RedirectToAction(nameof(CaseDetails), new { id = s.CaseId, tab = "sessions" });
        }
        DateTime? actualStartUtc = null, actualEndUtc = null, nextUtc = null;
        if (!string.IsNullOrWhiteSpace(actualStartJalali) && PersianDateHelper.TryJalaliDateTimeToUtc(actualStartJalali, actualStartTime, out var asU)) actualStartUtc = asU;
        if (!string.IsNullOrWhiteSpace(actualEndJalali) && PersianDateHelper.TryJalaliDateTimeToUtc(actualEndJalali, actualEndTime, out var aeU)) actualEndUtc = aeU;
        if (!string.IsNullOrWhiteSpace(nextSessionJalali) && PersianDateHelper.TryJalaliDateTimeToUtc(nextSessionJalali, nextSessionTime, out var nxU)) nextUtc = nxU;
        s.Status = CounselingSessionStatus.Held;
        s.CounselorAttended = counselorAttended;
        s.ParentAttended = parentAttended;
        s.StudentAttended = studentAttended;
        s.ActualStartUtc = actualStartUtc ?? DateTime.UtcNow;
        s.ActualEndUtc = actualEndUtc ?? DateTime.UtcNow;
        s.SessionSummaryFa = string.IsNullOrWhiteSpace(sessionSummaryFa) ? s.SessionSummaryFa : sessionSummaryFa.Trim();
        s.PrivateNoteFa = string.IsNullOrWhiteSpace(privateNoteFa) ? s.PrivateNoteFa : privateNoteFa.Trim();
        s.PublicRecommendationFa = string.IsNullOrWhiteSpace(publicRecommendationFa) ? s.PublicRecommendationFa : publicRecommendationFa.Trim();
        s.NextSessionAtUtc = nextUtc ?? s.NextSessionAtUtc;
        s.NextSessionNoteFa = string.IsNullOrWhiteSpace(nextSessionNoteFa) ? s.NextSessionNoteFa : nextSessionNoteFa.Trim();
        s.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        // رویداد تقویم دیگر Planned نماند (محرمانه: فقط کادر؛ عنوان عمومی)
        var c = await db.CounselingCases.IgnoreQueryFilters().AsNoTracking().Include(x => x.Student).FirstAsync(x => x.Id == s.CaseId);
        await calendarSync.SyncCounselingSessionAsync(s.SchoolId, s.Id,
            $"جلسهٔ مشاوره — {c.Student?.FirstName ?? "دانش‌آموز"} {c.Student?.LastName ?? ""}".Trim(),
            s.ScheduledStartUtc, s.ScheduledEndUtc, active: false);
        await auditService.LogAsync(nameof(CounselingSession), s.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"ثبت برگزاری جلسهٔ مشاوره پروندهٔ «{c.CaseNumber}» — حضور: مشاور/والد/دانش‌آموز={counselorAttended}/{parentAttended}/{studentAttended}.",
            schoolId: s.SchoolId);
        TempData["Success"] = "جلسه برگزارشده ثبت شد.";
        return RedirectToAction(nameof(CaseDetails), new { id = s.CaseId, tab = "sessions" });
    }

    /// <summary>
    /// OR-08.2 TASK 05: انتشار صریح توصیه برای یک مخاطب مشخص (والد/دانش‌آموز/معلم).
    /// فقط همین متن برای همان مخاطب نمایش داده می‌شود؛ یادداشت محرمانه هرگز منتشر نمی‌شود.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PublishRecommendation(Guid caseId, string textFa, CounselingAudience audience,
        Guid? targetGuardianId = null, Guid? targetStaffId = null)
    {
        if (!IsCounselor()) return Forbid();
        var (c, staff) = await MyCaseAsync(caseId);
        if (c is null || staff is null) return NotFound();
        if (string.IsNullOrWhiteSpace(textFa))
        {
            TempData["Error"] = "متن توصیه الزامی است.";
            return RedirectToAction(nameof(CaseDetails), new { id = caseId, tab = "recs" });
        }
        // هدف والد پیش‌فرض: سرپرست اصلی دانش‌آموز (اگر داده نشده)
        if (audience == CounselingAudience.Parent && targetGuardianId is null)
        {
            targetGuardianId = await db.StudentGuardians.IgnoreQueryFilters().AsNoTracking()
                .Where(g => g.StudentId == c.StudentId).OrderBy(g => g.IsPrimary ? 0 : 1)
                .Select(g => (Guid?)g.GuardianId).FirstOrDefaultAsync();
        }
        var entity = new CounselingRecommendation
        {
            SchoolId = c.SchoolId, CaseId = c.Id, TextFa = textFa.Trim(), Audience = audience,
            TargetGuardianId = audience == CounselingAudience.Parent ? targetGuardianId : null,
            TargetStaffId = audience == CounselingAudience.Teacher ? targetStaffId : null,
            PublishedByStaffId = staff.Id, PublishedAtUtc = DateTime.UtcNow, IsRevoked = false,
        };
        db.CounselingRecommendations.Add(entity);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(CounselingRecommendation), entity.Id.ToString(), AuditAction.Create,
            summaryFa: $"انتشار توصیهٔ مشاوره برای پروندهٔ «{c.CaseNumber}» — مخاطب: {CounselingRecommendation.AudienceFa(audience)}.",
            schoolId: c.SchoolId);
        TempData["Success"] = "توصیه برای مخاطب انتخاب‌شده منتشر شد.";
        return RedirectToAction(nameof(CaseDetails), new { id = caseId, tab = "recs" });
    }

    /// <summary>OR-08.2 TASK 05: لغو انتشار توصیهٔ منتشرشده (تا از دید مخاطب برداشته شود).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeRecommendation(Guid id)
    {
        if (!IsCounselor()) return Forbid();
        var staff = await MyStaffAsync();
        if (staff is null) return Forbid();
        var r = await db.CounselingRecommendations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == SchoolId && !x.IsDeleted && x.PublishedByStaffId == staff.Id);
        if (r is null) return NotFound();
        r.IsRevoked = true;
        r.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(CounselingRecommendation), r.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"لغو انتشار توصیهٔ مشاورهٔ پروندهٔ {r.CaseId}.", schoolId: r.SchoolId);
        TempData["Success"] = "انتشار توصیه لغو شد.";
        return RedirectToAction(nameof(CaseDetails), new { id = r.CaseId, tab = "recs" });
    }

    /// <summary>
    /// OR-08.2 TASK 07: خاتمهٔ پروندهٔ مشاوره — الزامی: نتیجهٔ نهایی و دلیل خاتمه.
    /// اقدامات باز تسلیم‌شده در خروجی هشدار داده می‌شوند (مانع خاتمه نیستند ولی گزارش می‌شوند).
    /// سوابق قبلی پاک/بازنویسی نمی‌شود (فقط وضعیت + فیلدهای خاتمه).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CloseCase(Guid id, string? finalOutcomeFa, string? closureReasonFa)
    {
        if (!IsCounselor()) return Forbid();
        var (c, _) = await MyCaseAsync(id);
        if (c is null) return NotFound();
        if (c.Status == CounselingCaseStatus.Closed)
        {
            TempData["Error"] = "این پرونده قبلاً خاتمه یافته است.";
            return RedirectToAction(nameof(CaseDetails), new { id, tab = "summary" });
        }
        if (string.IsNullOrWhiteSpace(finalOutcomeFa) || string.IsNullOrWhiteSpace(closureReasonFa))
        {
            TempData["Error"] = "برای خاتمهٔ پرونده، «نتیجهٔ نهایی» و «دلیل خاتمه» الزامی است.";
            return RedirectToAction(nameof(CaseDetails), new { id, tab = "summary" });
        }
        c.Status = CounselingCaseStatus.Closed;
        c.FinalOutcomeFa = finalOutcomeFa.Trim();
        c.ClosureReasonFa = closureReasonFa.Trim();
        c.ClosedAtUtc = DateTime.UtcNow;
        c.ClosedByUserId = UserId;
        c.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var openActions = await db.CounselingActions.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(a => a.CaseId == id && !a.IsDeleted && (a.Status == CounselingActionStatus.Open || a.Status == CounselingActionStatus.InProgress));
        await auditService.LogAsync(nameof(CounselingCase), c.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"خاتمهٔ پروندهٔ مشاوره «{c.CaseNumber}» — دلیل: {c.ClosureReasonFa} — نتیجه: {c.FinalOutcomeFa} (اقدامات باز در زمان خاتمه: {openActions}).",
            schoolId: c.SchoolId);
        TempData["Success"] = "پرونده خاتمه یافت." + (openActions > 0 ? $" ({openActions} اقدام پیگیری باز باقی مانده)" : "");
        return RedirectToAction(nameof(CaseDetails), new { id, tab = "summary" });
    }

    /// <summary>OR-08.2 TASK 07: بازگشایی پروندهٔ خاتمه‌یافته با ذکر دلیل (سوابق خاتمه قبلی پاک نمی‌شود).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReopenCase(Guid id, string? reopenReasonFa)
    {
        if (!IsCounselor()) return Forbid();
        var (c, _) = await MyCaseAsync(id);
        if (c is null) return NotFound();
        if (c.Status != CounselingCaseStatus.Closed)
        {
            TempData["Error"] = "فقط پروندهٔ خاتمه‌یافته قابل بازگشایی است.";
            return RedirectToAction(nameof(CaseDetails), new { id, tab = "summary" });
        }
        if (string.IsNullOrWhiteSpace(reopenReasonFa))
        {
            TempData["Error"] = "برای بازگشایی پرونده، ذکر دلیل الزامی است.";
            return RedirectToAction(nameof(CaseDetails), new { id, tab = "summary" });
        }
        c.Status = CounselingCaseStatus.Active;
        c.ReopenReasonFa = reopenReasonFa.Trim();
        c.ReopenedAtUtc = DateTime.UtcNow;
        c.ReopenedByUserId = UserId;
        c.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(CounselingCase), c.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"بازگشایی مجدد پروندهٔ مشاوره «{c.CaseNumber}» — دلیل: {c.ReopenReasonFa}.", schoolId: c.SchoolId);
        TempData["Success"] = "پرونده بازگشایی شد.";
        return RedirectToAction(nameof(CaseDetails), new { id, tab = "summary" });
    }

    /// <summary>OR-08.2 TASK 06: تعریف اقدام پیگیری اختصاصی پروندهٔ مشاوره (جدا از FollowUps عمومی).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAction(Guid caseId, string? titleFa, CounselingActionOwnerKind ownerKind = CounselingActionOwnerKind.Counselor,
        string? ownerStaffIdRaw = null, string? dueJalali = null, string? dueTime = null, string? descriptionFa = null)
    {
        if (!IsCounselor()) return Forbid();
        var (c, staff) = await MyCaseAsync(caseId);
        if (c is null || staff is null) return NotFound();
        if (c.Status == CounselingCaseStatus.Closed)
        {
            TempData["Error"] = "پروندهٔ خاتمه‌یافته؛ برای افزودن اقدام ابتدا پرونده را بازگشایی کنید.";
            return RedirectToAction(nameof(CaseDetails), new { id = caseId, tab = "actions" });
        }
        if (string.IsNullOrWhiteSpace(titleFa))
        {
            TempData["Error"] = "عنوان اقدام پیگیری الزامی است.";
            return RedirectToAction(nameof(CaseDetails), new { id = caseId, tab = "actions" });
        }
        Guid? ownerStaffId = null, ownerGuardianId = null, ownerStudentId = null;
        if (ownerKind == CounselingActionOwnerKind.Counselor) ownerStaffId = staff.Id;
        else if (ownerKind == CounselingActionOwnerKind.Parent)
            ownerGuardianId = await db.StudentGuardians.IgnoreQueryFilters().AsNoTracking()
                .Where(g => g.StudentId == c.StudentId).OrderBy(g => g.IsPrimary ? 0 : 1)
                .Select(g => (Guid?)g.GuardianId).FirstOrDefaultAsync();
        else if (ownerKind == CounselingActionOwnerKind.Student) ownerStudentId = c.StudentId;
        else if (ownerKind == CounselingActionOwnerKind.Teacher)
        {
            // مسئول معلم: از ورودی مجاز (ownerStaffIdRaw) — در فقدان انتخاب، null می‌ماند (بدون جعل)
            ownerStaffId = Guid.TryParse(ownerStaffIdRaw, out var sid2) ? sid2 : null;
        }
        DateTime? dueUtc = null;
        if (!string.IsNullOrWhiteSpace(dueJalali) && PersianDateHelper.TryJalaliDateTimeToUtc(dueJalali, dueTime, out var d)) dueUtc = d;
        var entity = new CounselingAction
        {
            SchoolId = c.SchoolId, CaseId = c.Id, TitleFa = titleFa.Trim(),
            DescriptionFa = string.IsNullOrWhiteSpace(descriptionFa) ? null : descriptionFa.Trim(),
            OwnerKind = ownerKind, OwnerStaffId = ownerStaffId, OwnerGuardianId = ownerGuardianId, OwnerStudentId = ownerStudentId,
            DueAtUtc = dueUtc, Status = CounselingActionStatus.Open, CreatedByStaffId = staff.Id,
        };
        db.CounselingActions.Add(entity);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(CounselingAction), entity.Id.ToString(), AuditAction.Create,
            summaryFa: $"تعریف اقدام پیگیری پروندهٔ «{c.CaseNumber}»: «{entity.TitleFa}» — مسئول: {CounselingAction.OwnerKindFa(ownerKind)}.",
            schoolId: c.SchoolId);
        TempData["Success"] = "اقدام پیگیری ثبت شد.";
        return RedirectToAction(nameof(CaseDetails), new { id = caseId, tab = "actions" });
    }

    /// <summary>OR-08.2 TASK 06: به‌روزرسانی وضعیت اقدام پیگیری (در حال انجام / انجام‌شده / لغو) + ثبت پیشرفت و نتیجه.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateAction(Guid id, CounselingActionStatus status, string? resultFa = null, string? progressNoteFa = null)
    {
        if (!IsCounselor()) return Forbid();
        var staff = await MyStaffAsync();
        if (staff is null) return Forbid();
        var a = await db.CounselingActions.IgnoreQueryFilters()
            .Include(x => x.Case)
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == SchoolId && !x.IsDeleted && x.Case!.CounselorStaffId == staff.Id);
        if (a is null) return NotFound();
        if (a.Status == CounselingActionStatus.Cancelled)
        {
            TempData["Error"] = "اقدام لغوشده قابل تغییر نیست.";
            return RedirectToAction(nameof(CaseDetails), new { id = a.CaseId, tab = "actions" });
        }
        if (status == CounselingActionStatus.Done && string.IsNullOrWhiteSpace(resultFa) && string.IsNullOrWhiteSpace(a.ResultFa))
        {
            TempData["Error"] = "برای «انجام‌شده» کردن اقدام، ثبت نتیجه الزامی است.";
            return RedirectToAction(nameof(CaseDetails), new { id = a.CaseId, tab = "actions" });
        }
        var before = a.Status;
        a.Status = status;
        if (!string.IsNullOrWhiteSpace(resultFa)) a.ResultFa = resultFa.Trim();
        if (!string.IsNullOrWhiteSpace(progressNoteFa)) a.ProgressNoteFa = progressNoteFa.Trim();
        if (status == CounselingActionStatus.Done) a.DoneAtUtc = DateTime.UtcNow;
        a.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(CounselingAction), a.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"به‌روزرسانی اقدام پیگیری «{a.TitleFa}» پروندهٔ «{a.Case?.CaseNumber}»: {CounselingAction.StatusFa(before)} → {CounselingAction.StatusFa(status)}.",
            schoolId: a.SchoolId);
        TempData["Success"] = "وضعیت اقدام پیگیری به‌روزرسانی شد.";
        return RedirectToAction(nameof(CaseDetails), new { id = a.CaseId, tab = "actions" });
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
