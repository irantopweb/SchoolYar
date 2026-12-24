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
/// OR-08.2 TASK 02 — ثبت ارجاع مشاوره توسط دانش‌آموز، والد، معلم، مدیر یا مشاور (متناسب با حوزهٔ دسترسی)
/// + فهرست ارجاعات خود.
/// </summary>
[Authorize]
public class CounselingController(
    SchoolYarDbContext db,
    IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private string ActiveRole => User.FindFirst("active_role")?.Value ?? "";

    /// <summary>دانش‌آموزانی که کاربر جاری حق ثبت ارجاع برایشان را دارد (دامنهٔ دسترسی).</summary>
    private async Task<List<(Guid Id, string Name)>> MyAllowedStudentsAsync()
    {
        var sid = SchoolId;
        if (sid is null) return new();
        var role = ActiveRole;
        if (role == AppRoles.Student)
        {
            var uid = UserId;
            var st = await db.Students.AsNoTracking().Where(s => s.UserId == uid && s.SchoolId == sid && !s.IsDeleted)
                .Select(s => new { s.Id, Name = s.FirstName + " " + s.LastName }).ToListAsync();
            return st.Select(s => (s.Id, s.Name)).ToList();
        }
        if (role == AppRoles.Parent)
        {
            var uid = UserId;
            var g = await db.Guardians.AsNoTracking().Where(x => x.UserId == uid).Select(x => x.Id).FirstOrDefaultAsync();
            var ids = await db.StudentGuardians.AsNoTracking().Where(x => x.GuardianId == g).Select(x => x.StudentId).ToListAsync();
            var st = await db.Students.AsNoTracking().Where(s => ids.Contains(s.Id) && s.SchoolId == sid && !s.IsDeleted)
                .Select(s => new { s.Id, Name = s.FirstName + " " + s.LastName }).ToListAsync();
            return st.Select(s => (s.Id, s.Name)).ToList();
        }
        if (role == AppRoles.Teacher)
        {
            var uid = UserId;
            var staffId = await db.StaffMembers.AsNoTracking().Where(s => s.UserId == uid).Select(s => (Guid?)s.Id).FirstOrDefaultAsync();
            if (staffId is null) return new();
            var classroomIds = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.TeacherStaffId == staffId && !s.IsDeleted).Select(s => s.ClassroomId).Distinct().ToListAsync();
            var st = await db.Students.AsNoTracking().Where(s => s.ClassroomId != null && classroomIds.Contains(s.ClassroomId.Value) && s.SchoolId == sid && !s.IsDeleted)
                .Select(s => new { s.Id, Name = s.FirstName + " " + s.LastName }).ToListAsync();
            return st.Select(s => (s.Id, s.Name)).ToList();
        }
        var all = await db.Students.AsNoTracking().Where(s => s.SchoolId == sid && !s.IsDeleted)
            .OrderBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new { s.Id, Name = s.FirstName + " " + s.LastName }).Take(200).ToListAsync();
        return all.Select(s => (s.Id, s.Name)).ToList();
    }

    public sealed class MyReferralRow
    {
        public Guid Id { get; set; }
        public string ReferenceNumber { get; set; } = "";
        public string TitleFa { get; set; } = "";
        public string StudentName { get; set; } = "";
        public string CategoryFa { get; set; } = "";
        public string StatusFa { get; set; } = "";
        public string Badge { get; set; } = "";
        public string RequestedAtFa { get; set; } = "";
        public string? ReturnReasonFa { get; set; }
        public string? CounselorName { get; set; }
    }

    /// <summary>OR-08.2 TASK 02: فهرست ارجاع‌هایی که کاربر جاری ثبت کرده است.</summary>
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var sid = SchoolId;
        if (sid is null) return Forbid();
        var uid = UserId;
        var raw = await db.CounselingReferrals.IgnoreQueryFilters().AsNoTracking()
            .Include(r => r.Student).Include(r => r.AssignedCounselorStaff)
            .Where(r => r.SchoolId == sid && !r.IsDeleted && r.RequestedByUserId == uid)
            .OrderByDescending(r => r.RequestedAtUtc).Take(50).ToListAsync();
        ViewData["Referrals"] = raw.Select(r => new MyReferralRow
        {
            Id = r.Id, ReferenceNumber = r.ReferenceNumber, TitleFa = r.TitleFa,
            StudentName = r.Student is null ? "—" : r.Student.FirstName + " " + r.Student.LastName,
            CategoryFa = CounselingReferral.CategoryFa(r.Category),
            StatusFa = CounselingReferral.ToFa(r.Status), Badge = CounselingReferral.BadgeClass(r.Status),
            RequestedAtFa = PersianDateHelper.ToJalaliDateTimeString(r.RequestedAtUtc),
            ReturnReasonFa = r.ReturnReasonFa,
            CounselorName = r.AssignedCounselorStaff is null ? null : r.AssignedCounselorStaff.FirstName + " " + r.AssignedCounselorStaff.LastName,
        }).ToList();
        ViewData["Title"] = "درخواست‌های مشاورهٔ من";
        return View();
    }

    /// <summary>OR-08.2 TASK 02: فرم ثبت ارجاع مشاوره (دانش‌آموز محدود به خودش؛ والد به فرزندان؛ معلم به دانش‌آموزان کلاس‌هایش؛ مدیر همه).</summary>
    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var students = await MyAllowedStudentsAsync();
        if (students.Count == 0)
        {
            TempData["Error"] = "دانش‌آموز مجاز برای ثبت ارجاع در دسترس شما نیست.";
            return RedirectToAction(nameof(Index));
        }
        ViewData["Students"] = students.Select(s => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(s.Name, s.Id.ToString())).ToList();
        ViewData["Categories"] = Enum.GetValues<CounselingCategory>()
            .Select(c => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(CounselingReferral.CategoryFa(c), c.ToString())).ToList();
        ViewData["Priorities"] = Enum.GetValues<CounselingPriority>()
            .Select(p => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(CounselingReferral.PriorityFa(p), p.ToString())).ToList();
        ViewData["Title"] = "ثبت درخواست مشاوره";
        return View();
    }

    /// <summary>OR-08.2 TASK 02: ثبت ارجاع مشاوره — اعتبارسنجی سمت سرور: دانش‌آموز باید در حوزهٔ دسترسی کاربر باشد.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Guid studentId, string titleFa, CounselingCategory category,
        string? descriptionFa, CounselingPriority priority = CounselingPriority.Normal)
    {
        var sid = SchoolId;
        if (sid is null) return Forbid();
        if (string.IsNullOrWhiteSpace(titleFa))
        {
            TempData["Error"] = "عنوان درخواست الزامی است.";
            return RedirectToAction(nameof(Create));
        }
        var allowed = await MyAllowedStudentsAsync();
        if (allowed.All(s => s.Id != studentId))
            return Forbid(); // خارج از حوزهٔ دسترسی — ارجاع ثبت نمی‌شود

        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == studentId && s.SchoolId == sid && !s.IsDeleted);
        if (student is null) return NotFound();

        var yearId = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
            .Where(y => y.SchoolId == sid).OrderByDescending(y => y.Id)
            .Select(y => (Guid?)y.Id).FirstOrDefaultAsync();
        if (yearId is null)
        {
            TempData["Error"] = "سال تحصیلی فعالی یافت نشد؛ با مدیر مدرسه هماهنگ کنید.";
            return RedirectToAction(nameof(Create));
        }

        var seq = (await db.CounselingReferrals.IgnoreQueryFilters().AsNoTracking().CountAsync(r => r.SchoolId == sid)) + 1;
        var refNo = $"CR-{seq:D4}";
        while (await db.CounselingReferrals.IgnoreQueryFilters().AnyAsync(r => r.SchoolId == sid && r.ReferenceNumber == refNo))
            refNo = $"CR-{++seq:D4}";

        var role = ActiveRole switch
        {
            AppRoles.Student => CounselingRequesterRole.Student,
            AppRoles.Parent => CounselingRequesterRole.Parent,
            AppRoles.Teacher => CounselingRequesterRole.Teacher,
            AppRoles.Counselor => CounselingRequesterRole.Counselor,
            _ => CounselingRequesterRole.SchoolAdmin,
        };
        var entity = new CounselingReferral
        {
            SchoolId = sid.Value,
            AcademicYearId = yearId.Value,
            StudentId = studentId,
            ReferenceNumber = refNo,
            TitleFa = titleFa.Trim(),
            Category = category,
            DescriptionFa = string.IsNullOrWhiteSpace(descriptionFa) ? null : descriptionFa.Trim(),
            Priority = priority,
            Status = CounselingReferralStatus.New,
            RequestedByRole = role,
            RequestedByUserId = UserId,
            RequestedAtUtc = DateTime.UtcNow,
        };
        db.CounselingReferrals.Add(entity);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(CounselingReferral), entity.Id.ToString(), AuditAction.Create,
            summaryFa: $"ثبت ارجاع مشاوره «{entity.ReferenceNumber}» برای دانش‌آموز «{student.FirstName} {student.LastName}» — از سوی {CounselingReferral.RequesterRoleFa(role)} — دسته: {CounselingReferral.CategoryFa(category)}.",
            schoolId: sid);
        TempData["Success"] = $"درخواست مشاوره با شمارهٔ {entity.ReferenceNumber} ثبت شد و برای بررسی مدیر/مشاور ارسال شد.";
        return RedirectToAction(nameof(Index));
    }
}
