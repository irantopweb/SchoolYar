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
/// OR-08.2 TASK 02 — صفحهٔ اداری مدیر برای بررسی و تخصیص ارجاع مشاوره به مشاور.
/// مدیر فقط فرآیند اداری را مدیریت می‌کند (وضعیت، مسئول، تاریخ)؛ به محتوای خصوصی مشاوره دسترسی ندارد.
/// </summary>
[Authorize]
public class CounselingAdminController(
    SchoolYarDbContext db,
    IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private string ActiveRole => User.FindFirst("active_role")?.Value ?? "";

    private bool IsManager() => ActiveRole is AppRoles.SchoolAdmin or AppRoles.Principal or AppRoles.DeputyEducation;

    public sealed class AdminRow
    {
        public Guid Id { get; set; }
        public string ReferenceNumber { get; set; } = "";
        public string TitleFa { get; set; } = "";
        public string StudentName { get; set; } = "";
        public string RequesterRoleFa { get; set; } = "";
        public string CategoryFa { get; set; } = "";
        public string PriorityFa { get; set; } = "";
        public CounselingReferralStatus Status { get; set; }
        public string StatusFa { get; set; } = "";
        public string Badge { get; set; } = "";
        public string RequestedAtFa { get; set; } = "";
        public string? CounselorName { get; set; }
    }

    /// <summary>OR-08.2 TASK 02: فهرست ارجاع‌های مدرسه برای بررسی و تخصیص (مدیر).</summary>
    [HttpGet]
    public async Task<IActionResult> Index(string? status)
    {
        if (!IsManager()) return Forbid();
        var sid = SchoolId;
        if (sid is null) return Forbid();
        var raw = await db.CounselingReferrals.IgnoreQueryFilters().AsNoTracking()
            .Include(r => r.Student).Include(r => r.AssignedCounselorStaff)
            .Where(r => r.SchoolId == sid && !r.IsDeleted)
            .OrderByDescending(r => r.RequestedAtUtc).Take(200).ToListAsync();
        if (Enum.TryParse<CounselingReferralStatus>(status, out var st)) raw = raw.Where(r => r.Status == st).ToList();
        ViewData["Referrals"] = raw.Select(r => new AdminRow
        {
            Id = r.Id, ReferenceNumber = r.ReferenceNumber, TitleFa = r.TitleFa,
            StudentName = r.Student is null ? "—" : r.Student.FirstName + " " + r.Student.LastName,
            RequesterRoleFa = CounselingReferral.RequesterRoleFa(r.RequestedByRole),
            CategoryFa = CounselingReferral.CategoryFa(r.Category),
            PriorityFa = CounselingReferral.PriorityFa(r.Priority),
            Status = r.Status, StatusFa = CounselingReferral.ToFa(r.Status), Badge = CounselingReferral.BadgeClass(r.Status),
            RequestedAtFa = PersianDateHelper.ToJalaliDateTimeString(r.RequestedAtUtc),
            CounselorName = r.AssignedCounselorStaff is null ? null : r.AssignedCounselorStaff.FirstName + " " + r.AssignedCounselorStaff.LastName,
        }).ToList();
        ViewData["Status"] = status ?? "";
        ViewData["Title"] = "مدیریت ارجاع‌های مشاوره";
        return View();
    }

    /// <summary>OR-08.2 TASK 02: صفحهٔ تخصیص ارجاع به مشاور + بررسی.</summary>
    [HttpGet]
    public async Task<IActionResult> Details(Guid id)
    {
        if (!IsManager()) return Forbid();
        var sid = SchoolId;
        if (sid is null) return Forbid();
        var r = await db.CounselingReferrals.IgnoreQueryFilters().AsNoTracking()
            .Include(x => x.Student).ThenInclude(s => s!.Classroom)
            .Include(x => x.AssignedCounselorStaff)
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == sid && !x.IsDeleted);
        if (r is null) return NotFound();
        ViewData["Referral"] = r;
        ViewData["Counselors"] = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && !s.IsDeleted && s.IsActive)
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(s.FirstName + " " + s.LastName + " (" + s.Position + ")", s.Id.ToString()))
            .ToListAsync();
        ViewData["Title"] = "بررسی ارجاع";
        return View();
    }

    /// <summary>OR-08.2 TASK 02: تخصیص ارجاع به مشاور (New/UnderReview/ReturnedForInfo → Assigned).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Assign(Guid id, Guid counselorStaffId)
    {
        if (!IsManager()) return Forbid();
        var sid = SchoolId;
        if (sid is null) return Forbid();
        var r = await db.CounselingReferrals.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == sid && !x.IsDeleted);
        if (r is null) return NotFound();
        if (r.Status is CounselingReferralStatus.CaseOpened or CounselingReferralStatus.Rejected or CounselingReferralStatus.Cancelled)
        {
            TempData["Error"] = "این ارجاع خاتمه یافته یا پرونده دارد و قابل تخصیص نیست.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var staff = await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == counselorStaffId && s.SchoolId == sid && !s.IsDeleted && s.IsActive);
        if (staff is null)
        {
            TempData["Error"] = "مشاور انتخاب‌شده معتبر نیست.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var before = r.Status;
        r.AssignedCounselorStaffId = staff.Id;
        r.Status = CounselingReferralStatus.Assigned;
        r.AssignedByUserId = UserId;
        r.AssignedAtUtc = DateTime.UtcNow;
        r.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(CounselingReferral), r.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"تخصیص ارجاع «{r.ReferenceNumber}» به مشاور «{staff.FirstName} {staff.LastName}» — وضعیت: {CounselingReferral.ToFa(before)} → {CounselingReferral.ToFa(r.Status)}.",
            schoolId: sid);
        TempData["Success"] = "ارجاع به مشاور تخصیص یافت.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>OR-08.2 TASK 02: رد ارجاع با ذکر دلیل (توسط مدیر).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(Guid id, string? reasonFa)
    {
        if (!IsManager()) return Forbid();
        var sid = SchoolId;
        if (sid is null) return Forbid();
        var r = await db.CounselingReferrals.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == id && x.SchoolId == sid && !x.IsDeleted);
        if (r is null) return NotFound();
        if (r.Status is CounselingReferralStatus.CaseOpened or CounselingReferralStatus.Rejected or CounselingReferralStatus.Cancelled)
        {
            TempData["Error"] = "این ارجاع قبلاً خاتمه یافته است.";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (string.IsNullOrWhiteSpace(reasonFa))
        {
            TempData["Error"] = "برای رد ارجاع، ذکر دلیل الزامی است.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var before = r.Status;
        r.Status = CounselingReferralStatus.Rejected;
        r.ReturnReasonFa = reasonFa.Trim();
        r.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(CounselingReferral), r.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"رد ارجاع «{r.ReferenceNumber}» توسط مدیر — وضعیت: {CounselingReferral.ToFa(before)} → {CounselingReferral.ToFa(r.Status)} — دلیل: {r.ReturnReasonFa}.",
            schoolId: sid);
        TempData["Success"] = "ارجاع رد شد.";
        return RedirectToAction(nameof(Details), new { id });
    }
}
