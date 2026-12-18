using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;

namespace SchoolYar.Web.Controllers;

/// <summary>
/// مدیریت انواع مدرک مدرسه (Phase 7.1 §0-4): تعریف انواع مدرک (الزامی/اختیاری، فرمت، حجم)
/// + الگوی اولیهٔ استاندارد بدون ایجاد رکورد تکراری.
/// </summary>
[Authorize]
public class DocumentTypesController(
    SchoolYarDbContext db,
    IAuditService audit) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    // الگوی پیش‌فرض مدارک مدارس — با Code ثابت تا از تکرار جلوگیری شود
    private static readonly (string Code, string Name, DocumentCategory Cat, bool Required)[] StandardTemplates =
    [
        ("DOC-BIRTH-CERT", "کپی شناسنامه", DocumentCategory.StudentAdmission, true),
        ("DOC-NATIONAL-ID", "کپی کارت ملی دانش‌آموز", DocumentCategory.StudentAdmission, true),
        ("DOC-GUARDIAN-ID", "کپی کارت ملی سرپرست", DocumentCategory.StudentAdmission, true),
        ("DOC-PHOTO", "تصویر پرسنلی", DocumentCategory.StudentGeneral, true),
        ("DOC-PREV-SCHOOL", "آخرین مدرک تحصیلی / کارنامهٔ قبلی", DocumentCategory.StudentAdmission, false),
        ("DOC-TRANSFER", "مکاتبه/تبدیل وضعیت از مدرسهٔ قبلی", DocumentCategory.StudentAdmission, false),
        ("DOC-HEALTH", "کارت سلامت / برگهٔ واکسیناسیون", DocumentCategory.StudentGeneral, false),
    ];

    [HttpGet]
    [HasPermission(Permissions.DocumentManage)]
    public async Task<IActionResult> Index()
    {
        var sid = SchoolId;
        if (sid is null) return View(new List<DocumentTypeRow>());
        var types = await db.DocumentTypes.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.SchoolId == sid && !t.IsDeleted)
            .OrderBy(t => t.Category).ThenBy(t => t.Name)
            .Select(t => new DocumentTypeRow
            {
                Id = t.Id, Name = t.Name, Code = t.Code ?? "",
                CategoryFa = DocumentRules.ToFa(t.Category),
                IsRequired = t.IsDefaultRequired, MaxSizeMb = t.MaxSizeMb,
                AllowedExtensions = t.AllowedExtensionsCsv, Description = t.Description,
            })
            .ToListAsync();
        ViewData["Title"] = "انواع مدرک";
        ViewData["Categories"] = Enum.GetValues<DocumentCategory>()
            .Select(c => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(DocumentRules.ToFa(c), ((int)c).ToString()));
        return View(types);
    }
    [HttpPost]
    [HasPermission(Permissions.DocumentManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string name, string? code = null, DocumentCategory category = default, bool isRequired = false, int maxSizeMb = 5, string? allowedExtensions = null, string? description = null)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        if (string.IsNullOrWhiteSpace(name))
        {
            TempData["Error"] = "عنوان مدرک الزامی است.";
            return RedirectToAction(nameof(Index));
        }
        var normalizedCode = string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();
        if (normalizedCode is not null &&
            await db.DocumentTypes.IgnoreQueryFilters().AnyAsync(t => t.SchoolId == sid && t.Code == normalizedCode && !t.IsDeleted))
        {
            TempData["Error"] = "کد این نوع مدرک تکراری است.";
            return RedirectToAction(nameof(Index));
        }
        var docType = new DocumentType
        {
            SchoolId = sid.Value, Name = name.Trim(), Code = normalizedCode, Category = category,
            IsDefaultRequired = isRequired, MaxSizeMb = maxSizeMb <= 0 ? 5 : maxSizeMb,
            AllowedExtensionsCsv = allowedExtensions?.Trim() ?? "", Description = description?.Trim(),
        };
        db.DocumentTypes.Add(docType);
        await db.SaveChangesAsync();
        await audit.LogAsync(nameof(DocumentType), docType.Id.ToString(), AuditAction.Create, summaryFa: $"نوع مدرک «{name}» تعریف شد.");
        TempData["Success"] = "نوع مدرک ثبت شد.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [HasPermission(Permissions.DocumentManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        var sid = SchoolId;
        var type = await db.DocumentTypes.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == id && !t.IsDeleted);
        if (type is null || (sid is Guid s && type.SchoolId != s)) return NotFound();
        db.DocumentTypes.Remove(type); // interceptor => حذف منطقی
        await db.SaveChangesAsync();
        await audit.LogAsync(nameof(DocumentType), id.ToString(), AuditAction.SoftDelete, summaryFa: $"نوع مدرک «{type.Name}» حذف شد.");
        TempData["Success"] = "نوع مدرک حذف شد.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>ایجاد الگوی اولیهٔ مدارک استاندارد — افزایشی و بدون ایجاد رکورد تکراری (Phase 7.1 §0-4).</summary>
    [HttpPost]
    [HasPermission(Permissions.DocumentManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SeedStandardTemplates()
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();
        var existingCodes = (await db.DocumentTypes.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.SchoolId == sid && !t.IsDeleted && t.Code != null)
            .Select(t => t.Code!).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = 0;
        foreach (var (code, name, cat, required) in StandardTemplates)
        {
            if (existingCodes.Contains(code)) continue; // جلوگیری از رکورد تکراری
            db.DocumentTypes.Add(new DocumentType
            {
                SchoolId = sid.Value, Name = name, Code = code, Category = cat,
                IsDefaultRequired = required, MaxSizeMb = 5, AllowedExtensionsCsv = "",
            });
            added++;
        }
        await db.SaveChangesAsync();
        if (added > 0)
            await audit.LogAsync(nameof(DocumentType), null, AuditAction.Create, summaryFa: $"{added} نوع مدرک از الگوی استاندارد ایجاد شد.");
        TempData[added > 0 ? "Success" : "Error"] = added > 0
            ? $"{added} نوع مدرک استاندارد اضافه شد."
            : "الگوی استاندارد قبلاً ایجاد شده است؛ مورد تکراری اضافه نشد.";
        return RedirectToAction(nameof(Index));
    }

    public sealed class DocumentTypeRow
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = "";
        public string Code { get; set; } = "";
        public string CategoryFa { get; set; } = "";
        public bool IsRequired { get; set; }
        public int MaxSizeMb { get; set; }
        public string AllowedExtensions { get; set; } = "";
        public string? Description { get; set; }
    }
}