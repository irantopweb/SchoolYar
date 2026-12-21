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
/// زیرسیستم مشترک فایل/تصویر/مدرک (Phase 3.2).
/// ذخیره خارج از wwwroot؛ دانلود فقط از این کنترلر با کنترل دسترسی.
/// تصویر: پردازش سمت سرور (نوع واقعی، ابعاد، Thumbnail، حذف Metadata) + نام تصادفی.
/// </summary>
[Authorize]
public class FilesController(
    SchoolYarDbContext db,
    IFileStorage storage,
    IImageService imageService,
    IAuditService audit,
    SchoolYar.Web.Services.IEducationAccessService access) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;
    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;
    private string ActiveRole => User.FindFirst("active_role")?.Value ?? "";

    private async Task<HashSet<string>> PermsAsync()
    {
        var uid = UserId;
        if (uid is null) return [];
        var evaluator = HttpContext.RequestServices.GetRequiredService<IPermissionEvaluator>();
        return await evaluator.GetEffectivePermissionsAsync(uid.Value, ActiveRole);
    }

    private bool Can(HashSet<string> perms, string permission) => perms.Contains("*") || perms.Contains(permission);

    // ===================== تصویر افراد =====================

    /// <summary>آپلود/تعویض تصویر دانش‌آموز یا کارمند (برش/چرخش سمت کلاینت ارسال می‌شود).</summary>
    [HttpPost]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<IActionResult> UploadPhoto(DocumentOwnerType ownerType, Guid ownerId, IFormFile file)
    {
        var perms = await PermsAsync();
        if (!Can(perms, Permissions.DocumentManage) && !Can(perms, Permissions.StaffManage) && !Can(perms, Permissions.StudentEdit))
            return Forbid();

        var exists = ownerType switch
        {
            DocumentOwnerType.Student => await db.Students.IgnoreQueryFilters().AnyAsync(s => s.Id == ownerId && s.SchoolId == SchoolId && !s.IsDeleted),
            DocumentOwnerType.Staff => await db.StaffMembers.IgnoreQueryFilters().AnyAsync(s => s.Id == ownerId && s.SchoolId == SchoolId && !s.IsDeleted),
            _ => false,
        };
        if (!exists) return NotFound("مالک تصویر یافت نشد.");
        if (file is null || file.Length == 0) { TempData["Error"] = "فایلی انتخاب نشده است."; return Back(); }
        if (file.Length > 4 * 1024 * 1024) { TempData["Error"] = "حجم تصویر بیش از ۴ مگابایت است."; return Back(); }

        await using var stream = file.OpenReadStream();
        var result = await imageService.ProcessAsync(stream, file.FileName, new ImageProcessingOptions());
        if (!result.Success) { TempData["Error"] = result.ErrorFa; return Back(); }

        var mainStored = await storage.SaveAsync(new MemoryStream(result.ImageBytes!), file.FileName,
            "photos/" + ownerType, SchoolId!.Value, 4 * 1024 * 1024);
        string? thumbStored = null;
        if (result.ThumbnailBytes is { Length: > 0 } thumb)
            thumbStored = (await storage.SaveAsync(new MemoryStream(thumb), file.FileName,
                "photos-thumbs/" + ownerType, SchoolId!.Value, 1024 * 1024)).RelativePath;

        string? oldMain, oldThumb;
        if (ownerType == DocumentOwnerType.Student)
        {
            var student = await db.Students.FirstAsync(s => s.Id == ownerId);
            oldMain = student.PhotoPath; oldThumb = student.PhotoThumbnailPath;
            student.PhotoPath = mainStored.RelativePath;
            student.PhotoThumbnailPath = thumbStored;
        }
        else
        {
            var staff = await db.StaffMembers.FirstAsync(s => s.Id == ownerId);
            oldMain = staff.PhotoPath; oldThumb = staff.PhotoThumbnailPath;
            staff.PhotoPath = mainStored.RelativePath;
            staff.PhotoThumbnailPath = thumbStored;
        }
        await db.SaveChangesAsync();

        // سیاست نگهداری: فایل قدیمی پس از موفقیت عملیات جدید حذف می‌شود
        if (!string.IsNullOrEmpty(oldMain)) await storage.DeleteAsync(oldMain);
        if (!string.IsNullOrEmpty(oldThumb)) await storage.DeleteAsync(oldThumb);

        await audit.LogAsync(nameof(Document), ownerId.ToString(), AuditAction.Update,
            summaryFa: $"تصویر {ownerType} به‌روزرسانی شد.");
        TempData["Success"] = "تصویر با موفقیت ذخیره شد.";
        return Back();
    }

    private IActionResult Back() =>
        Request.Headers["Referer"].ToString() is { Length: > 0 } r ? LocalRedirect(r) : RedirectToAction("Index", "Students");
    /// <summary>سرویس تصویر با کنترل دسترسی (هرگز از URL عمومی در دسترس نیست).</summary>
    [HttpGet]
    public async Task<IActionResult> Photo(DocumentOwnerType ownerType, Guid ownerId, bool thumb = false)
    {
        var perms = await PermsAsync();
        var path = ownerType switch
        {
            DocumentOwnerType.Student => thumb
                ? (await db.Students.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == ownerId && x.SchoolId == SchoolId && !x.IsDeleted))?.PhotoThumbnailPath
                : (await db.Students.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == ownerId && x.SchoolId == SchoolId && !x.IsDeleted))?.PhotoPath,
            DocumentOwnerType.Staff => thumb
                ? (await db.StaffMembers.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == ownerId && x.SchoolId == SchoolId && !x.IsDeleted))?.PhotoThumbnailPath
                : (await db.StaffMembers.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == ownerId && x.SchoolId == SchoolId && !x.IsDeleted))?.PhotoPath,
            // Phase 7.1.2 — تصویر متقاضی پذیرش (تا ثبت‌نام نهایی به درخواست تعلق دارد)
            DocumentOwnerType.AdmissionRequest => thumb
                ? (await db.AdmissionRequests.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == ownerId && x.SchoolId == SchoolId && !x.IsDeleted))?.PhotoThumbnailPath
                : (await db.AdmissionRequests.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == ownerId && x.SchoolId == SchoolId && !x.IsDeleted))?.PhotoPath,
            _ => null,
        };
        if (string.IsNullOrEmpty(path)) return NotFound();

        var role = ActiveRole;
        var allowed = role switch
        {
            AppRoles.Student => await db.Students.IgnoreQueryFilters().AnyAsync(s => s.Id == ownerId && s.UserId == UserId && !s.IsDeleted),
            AppRoles.Parent => await IsParentOfAsync(ownerId),
            _ => Can(perms, Permissions.StudentView) || Can(perms, Permissions.StaffView) || Can(perms, Permissions.DocumentView) || Can(perms, Permissions.AdmissionView),
        };
        if (!allowed) return Forbid();

        var stream = await storage.OpenReadAsync(path!);
        if (stream is null) return NotFound();
        return File(stream, path!.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png"
            : path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) ? "image/webp" : "image/jpeg");
    }

    private async Task<bool> IsParentOfAsync(Guid studentId)
    {
        var guardian = await db.Guardians.IgnoreQueryFilters().FirstOrDefaultAsync(g => g.UserId == UserId && !g.IsDeleted);
        if (guardian is null) return false;
        return await db.StudentGuardians.IgnoreQueryFilters()
            .AnyAsync(l => l.GuardianId == guardian.Id && l.StudentId == studentId && !l.IsDeleted);
    }
    // ===================== مدیریت مدارک =====================

    /// <summary>بارگذاری چند فایل برای یک مالک (دانش‌آموز/کارمند/تکلیف/محتوا/...).</summary>
    [HttpPost]
    [RequestSizeLimit(32 * 1024 * 1024)]
    public async Task<IActionResult> UploadDocuments(
        DocumentOwnerType ownerType, Guid? ownerId, Guid? documentTypeId, string? title, string? description,
        List<IFormFile>? files)
    {
        var perms = await PermsAsync();
        if (!Can(perms, Permissions.DocumentManage) && ownerType is DocumentOwnerType.Student or DocumentOwnerType.Staff)
            return Forbid();
        // Phase 7.1.2 — آپلود مدرک پذیرش با مجوز پذیرش یا مدیریت مدارک
        if (ownerType == DocumentOwnerType.AdmissionRequest
            && !Can(perms, Permissions.AdmissionCreate) && !Can(perms, Permissions.AdmissionProcess) && !Can(perms, Permissions.DocumentManage))
            return Forbid();
        // TASK 02/03: پیوست تکلیف — فقط با مجوز مدیریت تکلیف و برای تکلیفی که کاربر قابل مدیریت آن است (سیاست مشترک)
        if (ownerType == DocumentOwnerType.Homework)
        {
            if (!Can(perms, Permissions.HomeworkManage)) return Forbid();
            if (ownerId is not Guid hwId) { TempData["Error"] = "شناسهٔ تکلیف نامعتبر است."; return Back(); }
            var hwDoc = await db.Homeworks.IgnoreQueryFilters().FirstOrDefaultAsync(h => h.Id == hwId && h.SchoolId == SchoolId && !h.IsDeleted);
            if (hwDoc is null) { TempData["Error"] = "تکلیف یافت نشد."; return Back(); }
            if (!await access.CanManageHomeworkAsync(ActiveRole, UserId, hwDoc)) return Forbid();
        }
        if (files is null || files.Count == 0) { TempData["Error"] = "فایلی انتخاب نشده است."; return Back(); }

        foreach (var file in files)
        {
            if (file.Length == 0) continue;
            if (!DocumentRules.IsExtensionAllowed(file.FileName))
            { TempData["Error"] = $"پسوند فایل «{file.FileName}» مجاز نیست (فایل اجرایی/اسکریپت هرگز پذیرفته نمی‌شود)."; return Back(); }

            var maxMb = 8;
            if (documentTypeId is Guid dtId)
            {
                var dt = await db.DocumentTypes.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == dtId && t.SchoolId == SchoolId && !t.IsDeleted);
                if (dt is not null)
                {
                    maxMb = dt.MaxSizeMb;
                    if (!string.IsNullOrWhiteSpace(dt.AllowedExtensionsCsv))
                    {
                        var allowedExts = dt.AllowedExtensionsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                        if (!DocumentRules.IsExtensionAllowed(file.FileName, allowedExts))
                        { TempData["Error"] = $"برای نوع مدرک «{dt.Name}» پسوند «{file.FileName}» مجاز نیست."; return Back(); }
                    }
                }
            }
            if (file.Length > maxMb * 1024L * 1024)
            { TempData["Error"] = $"حجم «{file.FileName}» بیش از {maxMb} مگابایت است."; return Back(); }

            await using var fs = file.OpenReadStream();
            var stored = await storage.SaveAsync(fs, file.FileName, "documents/" + ownerType, SchoolId!.Value, maxMb * 1024L * 1024);
            db.Documents.Add(new Document
            {
                SchoolId = SchoolId!.Value,
                DocumentTypeId = documentTypeId,
                OwnerType = ownerType,
                OwnerId = ownerId,
                Title = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(file.FileName) : title,
                StoredFileName = stored.RelativePath,
                OriginalFileName = file.FileName,
                ContentType = stored.ContentType,
                SizeBytes = stored.SizeBytes,
                Sha256 = stored.Sha256,
                UploadedByUserId = UserId,
                UploadedAt = DateTime.UtcNow,
                Description = description,
                Version = 1,
            });
        }
        await db.SaveChangesAsync();
        await audit.LogAsync(nameof(Document), ownerId?.ToString() ?? "", AuditAction.Create,
            summaryFa: $"{files.Count} فایل بارگذاری شد.");
        TempData["Success"] = $"{files.Count} فایل بارگذاری شد.";
        return Back();
    }

    /// <summary>دانلود/پیش‌نمایش مدرک با کنترل دسترسی مبتنی بر مالک و نقش.</summary>
    [HttpGet]
    public async Task<IActionResult> Download(Guid id)
    {
        var doc = await db.Documents.IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.Id == id && d.SchoolId == SchoolId && !d.IsDeleted);
        if (doc is null) return NotFound();
        if (!await CanAccessDocumentAsync(doc)) return Forbid();
        var stream = await storage.OpenReadAsync(doc.StoredFileName);
        if (stream is null) return NotFound();
        return File(stream, doc.ContentType, doc.OriginalFileName);
    }

    /// <summary>فهرست JSON مدارک یک مالک (برای تب مدارک پرونده‌ها).</summary>
    [HttpGet]
    public async Task<IActionResult> ListForOwner(DocumentOwnerType ownerType, Guid ownerId)
    {
        var docsRaw = await db.Documents.IgnoreQueryFilters()
            .Include(d => d.DocumentType)
            .Where(d => d.SchoolId == SchoolId && d.OwnerType == ownerType && d.OwnerId == ownerId && !d.IsDeleted)
            .OrderByDescending(d => d.UploadedAt)
            .ToListAsync();
        // OR-06 TASK 01: فیلتر با سیاست مشترک دسترسی — متادیتا هم مثل خود فایل محافظت می‌شود
        var allowed = new List<object>();
        foreach (var d in docsRaw)
        {
            if (!await CanAccessDocumentAsync(d)) continue;
            allowed.Add(new { d.Id, d.Title, d.OriginalFileName, d.SizeBytes, d.UploadedAt, Status = d.ValidationStatus.ToString(), Type = d.DocumentType?.Name });
        }
        return Json(allowed);
    }
    /// <summary>تأیید یا رد مدرک (اعلام نقص).</summary>
    [HttpPost]
    public async Task<IActionResult> ValidateDocument(Guid id, bool approve, string? reason)
    {
        var perms = await PermsAsync();
        if (!Can(perms, Permissions.DocumentManage)) return Forbid();
        var doc = await db.Documents.IgnoreQueryFilters().FirstOrDefaultAsync(d => d.Id == id && d.SchoolId == SchoolId && !d.IsDeleted);
        if (doc is null) return NotFound();
        doc.ValidationStatus = approve ? DocumentValidationStatus.Approved : DocumentValidationStatus.Rejected;
        doc.ValidatedByUserId = UserId;
        doc.ValidatedAt = DateTime.UtcNow;
        doc.RejectedReason = approve ? null : reason;
        await db.SaveChangesAsync();
        TempData["Success"] = approve ? "مدرک تأیید شد." : "مدرک رد و اعلام نقص شد.";
        return Back();
    }

    /// <summary>حذف منطقی مدرک — فقط با تاییدیهٔ صریح (جلوگیری از حذف اشتباه).</summary>
    [HttpPost]
    public async Task<IActionResult> DeleteDocument(Guid id, string? confirmation)
    {
        var perms = await PermsAsync();
        if (!Can(perms, Permissions.DocumentManage)) return Forbid();
        if (confirmation != "تأیید حذف") { TempData["Error"] = "برای حذف، عبارت «تأیید حذف» را وارد کنید."; return Back(); }
        var doc = await db.Documents.IgnoreQueryFilters().FirstOrDefaultAsync(d => d.Id == id && d.SchoolId == SchoolId && !d.IsDeleted);
        if (doc is null) return NotFound();
        db.Documents.Remove(doc); // حذف منطقی توسط DbContext اعمال می‌شود
        await db.SaveChangesAsync();
        TempData["Success"] = "مدرک حذف شد.";
        return Back();
    }

    /// <summary>کنترل دسترسی به مدرک بر اساس نوع مالک و نقش کاربر.</summary>
    private async Task<bool> CanAccessDocumentAsync(Document doc)
    {
        var perms = await PermsAsync();
        if (perms.Contains("*") || Can(perms, Permissions.DocumentManage)) return true;
        return doc.OwnerType switch
        {
            DocumentOwnerType.Student => Can(perms, Permissions.StudentView) || await IsStudentVisibleToUserAsync(doc.OwnerId!.Value),
            DocumentOwnerType.Staff => Can(perms, Permissions.StaffView),
            DocumentOwnerType.Guardian => Can(perms, Permissions.GuardianView),
            DocumentOwnerType.Classroom => Can(perms, Permissions.ClassroomView) || Can(perms, Permissions.StudentView),
            DocumentOwnerType.Homework => await IsHomeworkAccessibleToUserAsync(doc.OwnerId!.Value),
            DocumentOwnerType.LearningContent => true,
            DocumentOwnerType.VirtualSession => await IsSessionParticipantAsync(doc.OwnerId!.Value),
            DocumentOwnerType.School => Can(perms, Permissions.StudentView) || Can(perms, Permissions.StaffView),
            // Phase 7.1.2 — مدارک متعلق به درخواست پذیرش
            DocumentOwnerType.AdmissionRequest => Can(perms, Permissions.AdmissionView) || Can(perms, Permissions.AdmissionProcess),
            _ => false,
        };
    }

    private async Task<bool> IsStudentVisibleToUserAsync(Guid studentId)
    {
        if (ActiveRole == AppRoles.Student)
            return await db.Students.IgnoreQueryFilters().AnyAsync(s => s.Id == studentId && s.UserId == UserId && !s.IsDeleted);
        if (ActiveRole == AppRoles.Parent)
            return await IsParentOfAsync(studentId);
        return false;
    }

    private async Task<bool> IsHomeworkVisibleToStudentAsync(Guid homeworkId)
        => ActiveRole == AppRoles.Student
            && await db.HomeworkSubmissions.IgnoreQueryFilters()
                .AnyAsync(s => s.HomeworkId == homeworkId && s.Student!.UserId == UserId && !s.IsDeleted);

    /// <summary>دسترسی به پیوست تکلیف (TASK 02/03): دانش‌آموزِ دارای پاسخ، یا معلم/کادرِ قابل مدیریتِ آن تکلیف (سیاست مشترک).</summary>
    private async Task<bool> IsHomeworkAccessibleToUserAsync(Guid homeworkId)
    {
        if (ActiveRole == AppRoles.Student)
            return await IsHomeworkVisibleToStudentAsync(homeworkId);
        var perms = await PermsAsync();
        if (!Can(perms, Permissions.HomeworkManage)) return false;
        var hw = await db.Homeworks.IgnoreQueryFilters()
            .FirstOrDefaultAsync(h => h.Id == homeworkId && h.SchoolId == SchoolId && !h.IsDeleted);
        if (hw is null) return false;
        return await access.CanManageHomeworkAsync(ActiveRole, UserId, hw);
    }

    private async Task<bool> IsSessionParticipantAsync(Guid sessionId)
    {
        var uid = UserId;
        if (uid is null) return false;
        return await db.VirtualClassSessions.IgnoreQueryFilters().AnyAsync(s => s.Id == sessionId && !s.IsDeleted
            && (s.TeacherStaff!.UserId == uid
                || db.Students.IgnoreQueryFilters().Any(st => st.UserId == uid && st.ClassroomId == s.ClassroomId && !st.IsDeleted)));
    }
}