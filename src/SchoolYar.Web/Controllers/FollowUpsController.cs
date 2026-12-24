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
/// OR-07.2.1 TASK 04 — گردش اجرایی اقدامات پیگیری جلسات (MeetingFollowUpAction):
/// پنل شخصی مسئول (معلم/والد/دانش‌آموز) + تصمیم مدیر (تأیید نهایی / بازگرداندن برای اصلاح / لغو).
/// همهٔ عملیات سمت سرور با ماشین حالت FollowUpWorkflow، کنترل مالکیت و Audit.
/// </summary>
[Authorize]
public class FollowUpsController(
    SchoolYarDbContext db,
    IAuditService audit) : Controller
{
    private Guid? SchoolId => Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;
    private Guid? UserId => Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;
    private string ActiveRole => User.FindFirst("active_role")?.Value ?? "";

    private async Task<StaffMember?> MyStaffAsync()
    {
        var uid = UserId;
        if (uid is null) return null;
        return await db.StaffMembers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == uid && !s.IsDeleted && s.IsActive);
    }

    private async Task<Guardian?> MyGuardianAsync()
    {
        var uid = UserId;
        if (uid is null) return null;
        return await db.Guardians.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(g => g.UserId == uid);
    }

    private async Task<Student?> MyStudentAsync()
    {
        var uid = UserId;
        if (uid is null) return null;
        return await db.Students.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == uid);
    }

    /// <summary>آیا کاربر جاری «مسئول» این اقدام است (بر اساس نوع مسئول)؟</summary>
    private async Task<bool> IsActionOwnerAsync(MeetingFollowUpAction a)
    {
        switch (a.OwnerKind)
        {
            case FollowUpOwnerKind.Parent:
                var g = await MyGuardianAsync();
                return g is not null && a.OwnerGuardianId == g.Id;
            case FollowUpOwnerKind.Student:
                var s = await MyStudentAsync();
                return s is not null && a.OwnerStudentId == s.Id;
            default:
                var st = await MyStaffAsync();
                return st is not null && a.OwnerStaffId == st.Id;
        }
    }

    /// <summary>آیا کاربر جاری «مدیر/بازبین» است؟ (کادر به‌جز معلم — مدیر مدرسه/معاون).</summary>
    private bool IsReviewer() => ActiveRole is AppRoles.SchoolAdmin or AppRoles.Principal or AppRoles.DeputyEducation;

    public sealed class FollowUpRow
    {
        public Guid Id { get; set; }
        public Guid MeetingId { get; set; }
        public string TitleFa { get; set; } = string.Empty;
        public string? DescriptionFa { get; set; }
        public FollowUpPriority Priority { get; set; }
        public string PriorityFa { get; set; } = string.Empty;
        public FollowUpActionStatus Status { get; set; }
        public string StatusFa { get; set; } = string.Empty;
        public string Badge { get; set; } = string.Empty;
        public bool IsOverdue { get; set; }
        public DateTime? DueAtUtc { get; set; }
        public string DueFa { get; set; } = "—";
        public string OwnerFa { get; set; } = "—";
        public FollowUpOwnerKind OwnerKind { get; set; }
        public string? ResultFa { get; set; }
        public string? EvidenceFa { get; set; }
        public string? ReviewNoteFa { get; set; }
        public string? RevisionReasonFa { get; set; }
        public string? CancellationReasonFa { get; set; }
        public string StudentNameFa { get; set; } = "—";
        public DateTime? ReviewedAtUtc { get; set; }
        public DateTime? CompletedAtUtc { get; set; }
        public DateTime? SubmittedForApprovalAtUtc { get; set; }
    }

    /// <summary>
    /// صفحهٔ «اقدامات پیگیری من» — برای هر نقش: مسئول فقط اقدامات خودش؛ مدیر کادر همهٔ اقدامات را می‌بیند
    /// (برای بازبینی). جستجو/فیلتر وضعیت بر اساس querystring.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Index(FollowUpActionStatus? status, bool overdueOnly = false)
    {
        var sid = SchoolId;
        if (sid is null) return Forbid();
        var q = db.MeetingFollowUpActions.IgnoreQueryFilters().AsNoTracking()
            .Include(a => a.Meeting).ThenInclude(m => m!.Student)
            .Include(a => a.OwnerStaff).Include(a => a.OwnerGuardian).Include(a => a.OwnerStudent)
            .Where(a => a.SchoolId == sid && !a.IsDeleted);

        var isReviewer = IsReviewer();
        var role = ActiveRole;
        if (role == AppRoles.Teacher)
        {
            var st = await MyStaffAsync();
            if (st is null) q = q.Where(a => false);
            else q = q.Where(a => a.OwnerKind == FollowUpOwnerKind.Staff && a.OwnerStaffId == st.Id);
        }
        else if (role == AppRoles.Parent)
        {
            var g = await MyGuardianAsync();
            if (g is null) q = q.Where(a => false);
            else q = q.Where(a => a.OwnerKind == FollowUpOwnerKind.Parent && a.OwnerGuardianId == g.Id);
        }
        else if (role == AppRoles.Student)
        {
            var s = await MyStudentAsync();
            if (s is null) q = q.Where(a => false);
            else q = q.Where(a => a.OwnerKind == FollowUpOwnerKind.Student && a.OwnerStudentId == s.Id);
        }
        if (status is FollowUpActionStatus stt) q = q.Where(a => a.Status == stt);

        var raw = await q.OrderByDescending(a => a.CreatedAt).ToListAsync();
        var rows = raw.Select(ToRow).ToList();
        if (overdueOnly) rows = rows.Where(r => r.IsOverdue).ToList();

        ViewData["Rows"] = rows;
        ViewData["IsReviewer"] = isReviewer;
        ViewData["StatusOptions"] = Enum.GetValues<FollowUpActionStatus>()
            .Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(MeetingFollowUpAction.ToFa(x), x.ToString())).ToList();
        // OR-07.2.4 TASK 04: تاریخچهٔ اصلاحات/تغییرات هر اقدام (از AuditLogs) — جدا از وضعیت جاری
        var idsStr = rows.Select(r => r.Id.ToString()).ToList();
        var history = idsStr.Count == 0
            ? new List<SchoolYar.Domain.Entities.AuditLog>()
            : await db.AuditLogs.IgnoreQueryFilters().AsNoTracking()
                .Where(l => l.EntityType == nameof(MeetingFollowUpAction) && idsStr.Contains(l.EntityId))
                .OrderByDescending(l => l.OccurredAt).ToListAsync();
        ViewData["History"] = history;
        ViewData["Title"] = isReviewer ? "اقدامات پیگیری جلسات (بازبینی مدیر)" : "اقدامات پیگیری من";
        return View();
    }

    // ===================== عملیات مسئول (شروع/ارسال نتیجه) — کنترل مالکیت + ماشین حالت =====================

    /// <summary>مسئول اقدام را «در حال انجام» می‌کند (از Pending یا NeedsRevision).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Start(Guid id)
    {
        var a = await db.MeetingFollowUpActions.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        if (a is null) return NotFound();
        if (a.SchoolId != SchoolId) return Forbid();
        if (!await IsActionOwnerAsync(a) && !IsReviewer()) return Forbid();
        if (!FollowUpWorkflow.CanTransition(a.Status, FollowUpActionStatus.InProgress))
        { TempData["Error"] = "در وضعیت فعلی امکان تغییر به «در حال انجام» وجود ندارد."; return RedirectToAction(nameof(Index)); }
        var before = a.Status;
        a.Status = FollowUpActionStatus.InProgress;
        await db.SaveChangesAsync();
        await audit.LogAsync(nameof(MeetingFollowUpAction), a.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"اقدام پیگیری «{a.TitleFa}»: وضعیت {MeetingFollowUpAction.ToFa(before)} → {MeetingFollowUpAction.ToFa(a.Status)} (شروع انجام).",
            schoolId: a.SchoolId);
        TempData["Success"] = "اقدام در وضعیت «در حال انجام» ثبت شد.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>مسئول نتیجه و مستندات را ثبت و برای تأیید مدیر ارسال می‌کند (CanSubmit).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(Guid id, string? resultFa, string? evidenceFa)
    {
        var a = await db.MeetingFollowUpActions.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        if (a is null) return NotFound();
        if (a.SchoolId != SchoolId) return Forbid();
        if (!await IsActionOwnerAsync(a)) return Forbid();
        if (string.IsNullOrWhiteSpace(resultFa))
        { TempData["Error"] = "برای ارسال نتیجه، ثبت «نتیجهٔ انجام» ضروری است."; return RedirectToAction(nameof(Index)); }
        if (!FollowUpWorkflow.CanSubmit(a.Status))
        { TempData["Error"] = "در وضعیت فعلی امکان ارسال نتیجه برای تأیید وجود ندارد."; return RedirectToAction(nameof(Index)); }
        var before = a.Status;
        a.ResultFa = resultFa.Trim();
        a.EvidenceFa = string.IsNullOrWhiteSpace(evidenceFa) ? a.EvidenceFa : evidenceFa.Trim();
        a.SubmittedForApprovalAtUtc = DateTime.UtcNow;
        a.CompletedAtUtc = DateTime.UtcNow;
        a.Status = FollowUpActionStatus.SubmittedForApproval;
        await db.SaveChangesAsync();
        await audit.LogAsync(nameof(MeetingFollowUpAction), a.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"ارسال نتیجهٔ اقدام پیگیری «{a.TitleFa}» برای تأیید مدیر: {MeetingFollowUpAction.ToFa(before)} → {MeetingFollowUpAction.ToFa(a.Status)}.",
            schoolId: a.SchoolId);
        TempData["Success"] = "نتیجهٔ اقدام ثبت و برای تأیید مدیر ارسال شد.";
        return RedirectToAction(nameof(Index));
    }

    // ===================== تصمیم مدیر (تأیید نهایی / بازگرداندن برای اصلاح / لغو) =====================

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(Guid id, string? reviewNoteFa)
    {
        var a = await db.MeetingFollowUpActions.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        if (a is null) return NotFound();
        if (a.SchoolId != SchoolId) return Forbid();
        if (!IsReviewer()) return Forbid();
        if (!FollowUpWorkflow.CanTransition(a.Status, FollowUpActionStatus.Approved))
        { TempData["Error"] = "این اقدام در وضعیت «در انتظار تأیید مدیر» نیست و قابل تأیید نیست."; return RedirectToAction(nameof(Index)); }
        var before = a.Status;
        a.Status = FollowUpActionStatus.Approved;
        a.ReviewedByUserId = UserId; a.ReviewedAtUtc = DateTime.UtcNow;
        a.ReviewNoteFa = string.IsNullOrWhiteSpace(reviewNoteFa) ? a.ReviewNoteFa : reviewNoteFa.Trim();
        await db.SaveChangesAsync();
        await audit.LogAsync(nameof(MeetingFollowUpAction), a.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"تأیید نهایی اقدام پیگیری «{a.TitleFa}» توسط مدیر: {MeetingFollowUpAction.ToFa(before)} → {MeetingFollowUpAction.ToFa(a.Status)}.",
            schoolId: a.SchoolId);
        TempData["Success"] = "نتیجهٔ اقدام تأیید نهایی شد.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestRevision(Guid id, string? reasonFa)
    {
        var a = await db.MeetingFollowUpActions.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        if (a is null) return NotFound();
        if (a.SchoolId != SchoolId) return Forbid();
        if (!IsReviewer()) return Forbid();
        if (string.IsNullOrWhiteSpace(reasonFa))
        { TempData["Error"] = "برای بازگرداندن اقدام برای اصلاح، ذکر دلیل ضروری است."; return RedirectToAction(nameof(Index)); }
        if (!FollowUpWorkflow.CanTransition(a.Status, FollowUpActionStatus.NeedsRevision))
        { TempData["Error"] = "فقط اقدام در انتظار تأیید مدیر یا تأیید نهایی‌شده قابل بازگرداندن برای اصلاح است."; return RedirectToAction(nameof(Index)); }
        var before = a.Status;
        // OR-07.2.4 TASK 04: بازگرداندن پس از تأیید نهایی نیز با دلیل مجاز است و در تاریخچه/وضعیت تفکیک می‌شود
        var postApproval = before == FollowUpActionStatus.Approved;
        a.Status = FollowUpActionStatus.NeedsRevision;
        a.RevisionReasonFa = postApproval ? $"[پس از تأیید نهایی] {reasonFa.Trim()}" : reasonFa.Trim();
        a.ReviewedByUserId = UserId; a.ReviewedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await audit.LogAsync(nameof(MeetingFollowUpAction), a.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"{(postApproval ? "بازگرداندن پس از تأیید نهایی" : "بازگرداندن")} اقدام پیگیری «{a.TitleFa}» برای اصلاح توسط مدیر: {MeetingFollowUpAction.ToFa(before)} → {MeetingFollowUpAction.ToFa(a.Status)} — دلیل: {reasonFa.Trim()}.",
            schoolId: a.SchoolId);
        TempData["Success"] = postApproval ? "اقدام تأییدشده با ذکر دلیل برای اصلاح بازگردانده شد." : "اقدام با ذکر دلیل برای اصلاح بازگردانده شد.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, string? reasonFa)
    {
        var a = await db.MeetingFollowUpActions.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        if (a is null) return NotFound();
        if (a.SchoolId != SchoolId) return Forbid();
        if (!IsReviewer() && !await IsActionOwnerAsync(a)) return Forbid();
        if (string.IsNullOrWhiteSpace(reasonFa))
        { TempData["Error"] = "برای لغو اقدام، ذکر دلیل ضروری است."; return RedirectToAction(nameof(Index)); }
        if (!FollowUpWorkflow.CanTransition(a.Status, FollowUpActionStatus.Cancelled))
        { TempData["Error"] = "این اقدام در وضعیت فعلی قابل لغو نیست (احتمالاً خاتمه یافته)."; return RedirectToAction(nameof(Index)); }
        var before = a.Status;
        a.Status = FollowUpActionStatus.Cancelled;
        a.CancellationReasonFa = reasonFa.Trim();
        await db.SaveChangesAsync();
        await audit.LogAsync(nameof(MeetingFollowUpAction), a.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"لغو اقدام پیگیری «{a.TitleFa}»: {MeetingFollowUpAction.ToFa(before)} → {MeetingFollowUpAction.ToFa(a.Status)} — دلیل: {reasonFa.Trim()}.",
            schoolId: a.SchoolId);
        TempData["Success"] = "اقدام پیگیری لغو شد.";
        return RedirectToAction(nameof(Index));
    }

    private static FollowUpRow ToRow(MeetingFollowUpAction a)
    {
        var owner = a.OwnerKind switch
        {
            FollowUpOwnerKind.Parent => a.OwnerGuardian is null ? "—" : a.OwnerGuardian.FirstName + " " + a.OwnerGuardian.LastName,
            FollowUpOwnerKind.Student => a.OwnerStudent is null ? "—" : a.OwnerStudent.FirstName + " " + a.OwnerStudent.LastName,
            _ => a.OwnerStaff is null ? "—" : a.OwnerStaff.FirstName + " " + a.OwnerStaff.LastName,
        };
        return new FollowUpRow
        {
            Id = a.Id, MeetingId = a.MeetingId, TitleFa = a.TitleFa, DescriptionFa = a.DescriptionFa,
            Priority = a.Priority, PriorityFa = MeetingFollowUpAction.PriorityFa(a.Priority),
            Status = a.Status, StatusFa = MeetingFollowUpAction.ToFa(a.Status), Badge = MeetingFollowUpAction.BadgeClass(a.Status),
            IsOverdue = a.IsOverdue(DateTime.UtcNow),
            DueAtUtc = a.DueAtUtc, DueFa = a.DueAtUtc is DateTime d ? PersianDateHelper.ToJalaliDateTimeString(d) : "—",
            OwnerFa = owner, OwnerKind = a.OwnerKind,
            ResultFa = a.ResultFa, EvidenceFa = a.EvidenceFa, ReviewNoteFa = a.ReviewNoteFa,
            RevisionReasonFa = a.RevisionReasonFa, CancellationReasonFa = a.CancellationReasonFa,
            StudentNameFa = a.Meeting?.Student is null ? "—" : a.Meeting.Student.FirstName + " " + a.Meeting.Student.LastName,
            ReviewedAtUtc = a.ReviewedAtUtc, CompletedAtUtc = a.CompletedAtUtc, SubmittedForApprovalAtUtc = a.SubmittedForApprovalAtUtc,
        };
    }
}
