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
using SchoolYar.Web.Services;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

/// <summary>
/// میز کار یکپارچگی ثبت‌نام و تخصیص کلاس (OR-05 فاز B) — دسترسی از کارت ناسازگاری مدیریت ظرفیت.
/// تشخیص از دادهٔ واقعی؛ اصلاح فقط با ویزارد، تأیید صریح، دلیل و Audit. بدون ثبت‌نام خودکار یا حذف گروهی.
/// </summary>
[Authorize]
[HasPermission(Permissions.AdmissionView)]
public class EnrollmentIntegrityController(
    SchoolYarDbContext db,
    IEnrollmentIntegrityService integrity,
    IPermissionEvaluator permissionEvaluator,
    IAuditService audit) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private async Task<HashSet<string>> PermsForUiAsync()
    {
        var uid = UserId;
        if (uid is null) return [];
        return await permissionEvaluator.GetEffectivePermissionsAsync(uid.Value, User.FindFirst("active_role")?.Value ?? "");
    }

    // ---------- میز کار (B02) + گزارش مدیریتی (B05) ----------
    [HttpGet]
    public async Task<IActionResult> Index(Guid? yearId, int? grade, Guid? classroomId, IntegrityIssueKind? issue, string? search)
    {
        var sid = SchoolId;
        if (sid is null) return View(new IntegrityWorkbenchViewModel());
        var model = await integrity.GetWorkbenchAsync(sid.Value, yearId, grade, classroomId, issue, search);
        var perms = await PermsForUiAsync();
        model.CanFix = perms.Contains("*") || perms.Contains(Permissions.AdmissionProcess) || perms.Contains(Permissions.SchoolManage);
        ViewData["Title"] = "میز کار یکپارچگی ثبت‌نام";
        ViewData["PageDescription"] = "تشخیص و اصلاح ناسازگاری ثبت‌نام و تخصیص کلاس از دادهٔ واقعی";
        return View(model);
    }

    // ---------- ویزارد اصلاح (B03) ----------
    // توجه: نام پارامتر «action» با مقدار مسیر (RouteData) تداخل می‌کند؛ از «fixAction» استفاده می‌شود.
    [HttpGet]
    public async Task<IActionResult> Wizard(Guid id, Guid? yearId, int step = 1, string fixAction = "", Guid? targetClassroomId = null)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var (row, history) = await integrity.GetCaseAsync(sid.Value, id, yearId);
        if (row is null) return NotFound();
        var vm = new IntegrityCaseViewModel
        {
            Row = row,
            Step = step == 2 ? 2 : 1,
            Action = fixAction,
            TargetClassroomId = targetClassroomId,
            History = history,
        };
        // کلاس‌های قابل انتخاب (همان سال هدف) برای اقدام «انتخاب کلاس»
        vm.AvailableClassrooms = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SchoolId == sid.Value && c.AcademicYearId == row.TargetYearId && !c.IsDeleted && c.IsActive)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new FilterOptionEx { Id = c.Id, Title = c.Name + " (پایه " + c.GradeLevel + ")" })
            .ToListAsync();
        if (vm.Step == 2 && !string.IsNullOrWhiteSpace(fixAction))
        {
            var (previewLines, validationLines, ok) = await integrity.BuildPreviewAsync(sid.Value, id, row.TargetYearId, fixAction, targetClassroomId);
            vm.PreviewLines = previewLines;
            vm.ValidationLines = validationLines;
            vm.ValidationOk = ok;
            if (!ok)
                vm.ErrorFa = string.Join(" | ", validationLines.Where(v => v.StartsWith("✗")).Select(v => v.Substring(2)));
        }
        ViewData["Title"] = $"بررسی مورد: {row.FullName}";
        return View(vm);
    }

    /// <summary>اجرای اصلاح با تأیید صریح و دلیل (Audit تراکنشی در سرویس).</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Fix(Guid id, Guid yearId, string fixAction, Guid? targetClassroomId, string? reason, bool confirm)
    {
        if (!confirm)
        {
            TempData["Error"] = "تأیید نهایی اصلاح الزامی است.";
            return RedirectToAction(nameof(Wizard), new { id, yearId, step = 2, fixAction, targetClassroomId });
        }
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var uid = UserId ?? Guid.Empty;
        var (ok, msg) = await integrity.ApplyCorrectionAsync(sid.Value, id, yearId, fixAction, targetClassroomId, reason ?? "", uid);
        TempData[ok ? "Success" : "Error"] = msg;
        return RedirectToAction(nameof(Index), new { yearId });
    }

    // ---------- خروجی Excel گزارش (B05 — بازاستفاده از ExcelExporter موجود) ----------
    [HttpGet]
    public async Task<IActionResult> Export(Guid? yearId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var model = await integrity.GetWorkbenchAsync(sid.Value, yearId, null, null, null, null);
        List<ExcelColumn> cols =
        [
            new("شماره پرونده", r => ((IntegrityRow)r).FileNumber),
            new("نام و نام خانوادگی", r => ((IntegrityRow)r).FullName),
            new("وضعیت دانش‌آموز", r => ((IntegrityRow)r).StatusFa),
            new("کلاس تخصیص‌یافته", r => ((IntegrityRow)r).ClassName),
            new("پایه", r => ((IntegrityRow)r).ClassroomGrade?.ToString()),
            new("سال کلاس", r => ((IntegrityRow)r).ClassroomYearTitle),
            new("سال پرونده", r => ((IntegrityRow)r).StudentYearTitle),
            new("نوع ناسازگاری", r => ((IntegrityRow)r).IssueFa),
            new("درجه اهمیت", r => ((IntegrityRow)r).SeverityFa),
            new("علت دقیق", r => ((IntegrityRow)r).ReasonFa),
            new("پیشنهاد اصلاح", r => ((IntegrityRow)r).SuggestionFa),
            new("تعداد سوابق ثبت‌نام", r => ((IntegrityRow)r).EnrollmentCount.ToString()),
        ];
        var bytes = ExcelExporter.Export(model.Rows.Cast<object>(), cols, "یکپارچگی ثبت‌نام");
        await audit.LogAsync(nameof(StudentEnrollment), "workbench", AuditAction.Update,
            summaryFa: $"خروجی Excel میز کار یکپارچگی ثبت‌نام تولید شد ({model.Rows.Count} ردیف).", schoolId: sid);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"enrollment-integrity-{DateTime.UtcNow:yyyyMMdd-HHmm}.xlsx");
    }
}