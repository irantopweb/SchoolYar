using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

// ===================== مدیریت مدارک و فایل‌ها =====================

/// <summary>دستهٔ مدرک؛ مبنای کنترل دسترسی و سیاست نگهداری.</summary>
public enum DocumentCategory
{
    StudentAdmission = 0,
    StudentGeneral = 1,
    StaffHr = 2,
    StaffCertification = 3,
    Homework = 4,
    LearningContent = 5,
    VirtualClass = 6,
    SchoolGeneral = 7,
    Other = 8,
}

public enum DocumentValidationStatus
{
    /// <summary>در انتظار بررسی</summary>
    Pending = 0,
    /// <summary>تأیید شده</summary>
    Approved = 1,
    /// <summary>رد شده (با اعلام نقص)</summary>
    Rejected = 2,
    /// <summary>نیازمند اصلاح (Phase 6)</summary>
    NeedsCorrection = 3,
    /// <summary>معاف از ارائه (Phase 6 — در درصد تکمیل اثر ندارد)</summary>
    Exempt = 4,
}

/// <summary>قواعد خالص اعتبارسنجی فایل (قابل تست بدون EF/HTTP).</summary>
public static class DocumentRules
{
    /// <summary>پسوند‌های مجاز پیش‌فرض (JPEG/PNG/WebP برای تصویر؛ اسناد اداری).</summary>
    public static readonly string[] DefaultAllowedExtensions =
        ["pdf", "jpg", "jpeg", "png", "webp", "doc", "docx", "xls", "xlsx", "txt"];

    /// <summary>پسوند‌هایی که هرگز بارگذاری نمی‌شوند (فایل اجرایی و اسکریپت).</summary>
    public static readonly string[] ForbiddenExtensions =
        ["exe", "dll", "bat", "cmd", "sh", "ps1", "msi", "scr", "js", "jar", "apk", "vbs", "reg"];

    public static bool IsExtensionAllowed(string fileName, IEnumerable<string>? allowed = null)
    {
        var ext = System.IO.Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        if (ForbiddenExtensions.Contains(ext)) return false;
        if (ext.Length == 0) return false;
        var list = allowed?.Select(a => a.Trim().TrimStart('.').ToLowerInvariant()).Where(a => a.Length > 0).ToList();
        return list is null || list.Count == 0 || list.Contains(ext);
    }

    public static string BadgeClass(DocumentValidationStatus s) => s switch
    {
        DocumentValidationStatus.Approved => "status-active",
        DocumentValidationStatus.Rejected => "status-danger",
        DocumentValidationStatus.NeedsCorrection => "status-pending",
        DocumentValidationStatus.Exempt => "status-info",
        _ => "status-pending",
    };

    public static string ToFa(DocumentCategory c) => c switch
    {
        DocumentCategory.StudentAdmission => "مدارک پذیرش",
        DocumentCategory.StudentGeneral => "مدارک دانش‌آموز",
        DocumentCategory.StaffHr => "مدارک استخدامی",
        DocumentCategory.StaffCertification => "گواهینام‌های تخصصی",
        DocumentCategory.Homework => "فایل تکلیف",
        DocumentCategory.LearningContent => "محتوای آموزشی",
        DocumentCategory.VirtualClass => "کلاس مجازی",
        DocumentCategory.SchoolGeneral => "عمومی مدرسه",
        _ => "سایر",
    };

    public static string ToFa(DocumentValidationStatus s) => s switch
    {
        DocumentValidationStatus.Approved => "تأیید شده",
        DocumentValidationStatus.Rejected => "رد شده",
        DocumentValidationStatus.NeedsCorrection => "نیازمند اصلاح",
        DocumentValidationStatus.Exempt => "معاف از ارائه",
        _ => "در انتظار بررسی",
    };
}

/// <summary>نوع مدرک تعریف‌شده توسط مدرسه (الزامات هر فرایند).</summary>
public class DocumentType : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public DocumentCategory Category { get; set; } = DocumentCategory.Other;
    public string? Description { get; set; }
    /// <summary>آیا به‌صورت پیش‌فرض برای همهٔ پرونده‌های این دسته الزامی است؟</summary>
    public bool IsDefaultRequired { get; set; }
    /// <summary>حداکثر حجم مجاز (مگابایت).</summary>
    public int MaxSizeMb { get; set; } = 5;
    /// <summary>CSV پسوند‌های مجاز (خالی = پیش‌فرض سامانه).</summary>
    public string AllowedExtensionsCsv { get; set; } = string.Empty;
}

/// <summary>مالک فایل/مدرک — کنترل دسترسی بر اساس همین نوع اعمال می‌شود.</summary>
public enum DocumentOwnerType
{
    Student = 0,
    Staff = 1,
    Guardian = 2,
    Classroom = 3,
    School = 4,
    Homework = 5,
    LearningContent = 6,
    VirtualSession = 7,
    /// <summary>درخواست پذیرش (Phase 7.1.2) — مدارک تا ثبت‌نام نهایی به درخواست تعلق دارند.</summary>
    AdmissionRequest = 8,
}

/// <summary>
/// فایل/مدرک بارگذاری‌شده. مسیر ذخیره خارج از wwwroot است و دانلود فقط از طریق
/// کنترلر با کنترل دسترسی انجام می‌شود (بند 24 مأموریت Phase 3).
/// </summary>
public class Document : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid? DocumentTypeId { get; set; }
    public DocumentType? DocumentType { get; set; }
    public DocumentOwnerType OwnerType { get; set; }
    /// <summary>شناسه مالک (دانش‌آموز/کارمند/تکلیف/…) — null یعنی عمومی مدرسه.</summary>
    public Guid? OwnerId { get; set; }
    public string Title { get; set; } = string.Empty;
    /// <summary>نام تصادفی فایل روی دیسک (هرگز نام اصلی کاربر نیست).</summary>
    public string StoredFileName { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    /// <summary>امضای SHA-256 برای یکپارچگی و تشخیص تکرار.</summary>
    public string? Sha256 { get; set; }
    public Guid? UploadedByUserId { get; set; }
    public DateTime UploadedAt { get; set; }
    public string? Description { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public DocumentValidationStatus ValidationStatus { get; set; } = DocumentValidationStatus.Pending;
    public Guid? ValidatedByUserId { get; set; }
    public DateTime? ValidatedAt { get; set; }
    /// <summary>توضیح نقص هنگام رد مدرک.</summary>
    public string? RejectedReason { get; set; }
    /// <summary>شماره نسخه (مدیریت نسخه‌های مدرک).</summary>
    public int Version { get; set; } = 1;
    public Guid? PreviousVersionId { get; set; }
}
// ===================== مدیریت تکالیف =====================

/// <summary>چرخهٔ حیات تکلیف (تعریف توسط معلم).</summary>
public enum HomeworkStatus
{
    /// <summary>پیش‌نویس (draft)</summary>
    Draft = 0,
    /// <summary>زمان‌بندی‌شده برای انتشار آینده</summary>
    Scheduled = 1,
    /// <summary>منتشر شده</summary>
    Published = 2,
    /// <summary>بسته (مهلت گذشته)</summary>
    Closed = 3,
    /// <summary>بایگانی</summary>
    Archived = 4,
}

/// <summary>نوع پاسخ مورد انتظار از دانش‌آموز.</summary>
public enum HomeworkResponseKind
{
    Text = 0,
    File = 1,
    Image = 2,
    TextAndFile = 3,
}

/// <summary>وضعیت پاسخ تک‌تک دانش‌آموزان.</summary>
public enum SubmissionStatus
{
    NotSubmitted = 0,
    Draft = 1,
    Submitted = 2,
    Late = 3,
    UnderReview = 4,
    ReturnedForRevision = 5,
    Graded = 6,
    PublishedResult = 7,
}

/// <summary>قواعد خالص چرخهٔ تکلیف (قابل تست، بدون EF/HTTP).</summary>
public static class HomeworkRules
{
    /// <summary>انتقال‌های مجاز وضعیت تکلیف.</summary>
    public static bool CanTransition(HomeworkStatus from, HomeworkStatus to) => (from, to) switch
    {
        (HomeworkStatus.Draft, HomeworkStatus.Scheduled) => true,
        (HomeworkStatus.Draft, HomeworkStatus.Published) => true,
        (HomeworkStatus.Scheduled, HomeworkStatus.Published) => true,
        (HomeworkStatus.Scheduled, HomeworkStatus.Draft) => true,
        (HomeworkStatus.Published, HomeworkStatus.Closed) => true,
        (HomeworkStatus.Published, HomeworkStatus.Archived) => true,
        (HomeworkStatus.Closed, HomeworkStatus.Archived) => true,
        (HomeworkStatus.Closed, HomeworkStatus.Published) => true, // بازگشایی تا پایان دورهٔ تصحیح
        _ => false,
    };

    /// <summary>آیا دانش‌آموز می‌تواند/باید ارسال کند؟</summary>
    public static bool CanSubmit(Homework hw, SubmissionStatus current, DateTime nowUtc)
    {
        if (hw.Status != HomeworkStatus.Published && hw.Status != HomeworkStatus.Closed) return false;
        // پایان مهلت: چنانچه تحویل با تأخیر مجاز نباشد، پس از مهلت امکان ارسال/تغییر پاسخ وجود ندارد
        // (درخواست اصلاح معلم از قاعده مستثنا است چون صریحاً بازگردانده شده است).
        var pastDue = hw.DueAtUtc is DateTime due && nowUtc > due;
        if (pastDue && !hw.AllowLateSubmission && current is SubmissionStatus.NotSubmitted or SubmissionStatus.Draft)
            return false;
        return current switch
        {
            SubmissionStatus.NotSubmitted => true,
            SubmissionStatus.Draft => true,
            SubmissionStatus.ReturnedForRevision => hw.AllowResubmission,
            // OR-07.2 TASK 07: Submitted و Late هر دو «تحویل نهایی» هستند و پاسخ قفل است؛
            // مجاز بودن تحویل اولیه با تأخیر (AllowLateSubmission) به معنی مجاز بودن ارسال نامحدود پاسخ نیست.
            // بازکردن مجدد فقط با ReturnedForRevision صریح معلم (allowResubmission) ممکن است.
            SubmissionStatus.Submitted or SubmissionStatus.UnderReview => false,
            SubmissionStatus.Late => false,
            SubmissionStatus.Graded or SubmissionStatus.PublishedResult => false,
            _ => false,
        };
    }

    /// <summary>آیا ارسال پس از مهلت «با تأخیر» محسوب می‌شود؟</summary>
    public static bool IsLate(Homework hw, DateTime nowUtc) =>
        hw.DueAtUtc is DateTime due && nowUtc > due;

    /// <summary>
    /// OR-07.1 TASK 01: سیاست یکپارچهٔ «ذخیرهٔ پیش‌نویس» (UI و سرور از همین استفاده کنند).
    /// وقتی که دانش‌آموز در وضعیتی قابل اقدام است (تحویل نهایی نشده): NotSubmitted / Draft / ReturnedForRevision / Late.
    /// پس از تحویل نهایی (Submitted/UnderReview/Graded/PublishedResult) ذخیرهٔ پیش‌نویس مجاز نیست.
    /// این مکمل <see cref="CanSubmit"/> است — به‌جای «همیشه مجاز» بودن پیش‌نویس در سرور.
    /// </summary>
    public static bool CanSaveDraft(Homework hw, SubmissionStatus current)
    {
        if (hw.Status != HomeworkStatus.Published && hw.Status != HomeworkStatus.Closed) return false;
        // OR-07.2 TASK 07: Late (تحویل نهایی با تأخیر) قفل است؛ پیش‌نویس فقط پیش از تحویل نهایی مجاز است.
        return current is SubmissionStatus.NotSubmitted or SubmissionStatus.Draft
            or SubmissionStatus.ReturnedForRevision;
    }

    /// <summary>
    /// OR-07.1 TASK 01 / OR-07.2 TASK 07: آیا این وضعیت «نیازمند اقدام دانش‌آموز» است؟ (در بخش «تکالیف باز»)
    /// NotSubmitted / Draft / ReturnedForRevision → نیازمند اقدام.
    /// Late (تحویل‌شده با تأخیر) «انجام‌شده» است و دیگر در «در انتظار اقدام» جایش نیست.
    /// </summary>
    public static bool NeedsStudentAction(SubmissionStatus status) =>
        status is SubmissionStatus.NotSubmitted or SubmissionStatus.Draft
            or SubmissionStatus.ReturnedForRevision;

    /// <summary>
    /// OR-07.1 TASK 01 / OR-07.2 TASK 07: آیا این وضعیت «انجام‌شده» محسوب می‌شود؟ (بخش جدا از «باز»)
    /// Submitted / Late / UnderReview / Graded / PublishedResult.
    /// </summary>
    public static bool IsSubmittedOrDone(SubmissionStatus status) =>
        status is SubmissionStatus.Submitted or SubmissionStatus.Late or SubmissionStatus.UnderReview
            or SubmissionStatus.Graded or SubmissionStatus.PublishedResult;

    /// <summary>
    /// OR-07.1 TASK 01: کلید مرتب‌سازی یک ردیف تکلیف دانش‌آموز (کوچک‌تر = اولویت بیشتر).
    /// اولویت: (0) نیازمند اقدام با مهلت گذشته (فوری) → (1) نیازمند اقدام با مهلت نزدیک/آینده →
    /// (2) انجام‌شده‌ها)؛ در هر گروه، مهلت نزدیک‌تر اول، و بدون مهلت آخر. وضعیت‌های ناشناخته در دستهٔ ۲.
    /// </summary>
    public static (int Bucket, DateTime DueSortKey) StudentOrderingKey(SubmissionStatus status, DateTime? dueAtUtc, DateTime nowUtc)
    {
        // دسته‌بندی: 0 = فوری (باز و گذشته از مهلت)، 1 = باز آینده، 2 = انجام‌شده/سایر
        int bucket;
        if (NeedsStudentAction(status))
            bucket = dueAtUtc is DateTime due && due < nowUtc ? 0 : 1;
        else bucket = 2;
        // مهلت نزدیک‌تر اول؛ بدون مهلت در انتهای دستهٔ خودش (DateTime.MaxValue)
        var dueKey = dueAtUtc ?? DateTime.MaxValue;
        return (bucket, dueKey);
    }

    /// <summary>
    /// OR-07.1 TASK 01: مرتب‌سازی فهرست (id, status, dueUtc) بر اساس اولویت واقعی (باز-فوری، باز آینده، انجام‌شده).
    /// خالص و قابل تست؛ در StudentPortal برای داشبورد/درس/تکالیف استفاده می‌شود.
    /// </summary>
    public static List<(Guid Id, SubmissionStatus Status, DateTime? DueAtUtc)> SortForStudent(
        IEnumerable<(Guid Id, SubmissionStatus Status, DateTime? DueAtUtc)> rows, DateTime nowUtc)
        => rows.OrderBy(r => StudentOrderingKey(r.Status, r.DueAtUtc, nowUtc).Bucket)
               .ThenBy(r => StudentOrderingKey(r.Status, r.DueAtUtc, nowUtc).DueSortKey)
               .ToList();

    /// <summary>
    /// OR-07.1 TASK 01: آیا مهلت این تکلیف «نامعتبر/مشکوک» است؟ (برای ابزار شناسایی و اصلاح کنترل‌شده)
    /// نشانه‌ها: سال بیرون از بازهٔ معقول ۱۹۰۰–۲۱۰۰ میلادی (مثلاً ۰۷۸۴ یا ۱۴۰۵ میلادی که نتیجهٔ تفسیر سال شمسی
    /// به‌جای میلادی است). بدون حدس‌زدن: صرفاً پرچم‌گذاری می‌کند.
    /// </summary>
    /// <summary>
    /// OR-07.2 TASK 07: کوتاه‌شناسهٔ پایدار تکلیف (۶ کاراکتر از ابتدای Id) برای تمایز تکالیف هم‌نام
    /// در تقویم و اعلان‌ها — بدون حذف رکوردهای متفاوت؛ فقط قابل تفکیک‌کردن نمایش.
    /// </summary>
    public static string ShortCode(Guid homeworkId) => homeworkId.ToString("N")[..6].ToUpperInvariant();

    public static bool IsSuspiciousDueDate(DateTime? dueUtc)
    {
        if (dueUtc is null) return false;
        var y = dueUtc.Value.Year;
        return y < 1900 || y > 2100;
    }

    /// <summary>OR-07.1 TASK 01: توضیح فارسی علت مشکوک‌بودن مهلت (برای نمایش در ابزار اصلاح).</summary>
    public static string SuspiciousDueDateReason(DateTime? dueUtc)
    {
        if (!IsSuspiciousDueDate(dueUtc)) return "";
        var y = dueUtc!.Value.Year;
        return y is >= 1300 and <= 1500
            ? $"سال {y} شبیه سال شمسی است که به‌جای میلادی ثبت شده — بدون تأیید مدیر نباید تاریخ صحیح حدس زده شود."
            : $"سال {y} بیرون از بازهٔ معقول ۱۹۰۰–۲۱۰۰ میلادی است.";
    }

    /// <summary>OR-07.2.4 TASK 03: عبارت فارسی نمایش‌داده‌شده به‌جای تاریخ مشکوک.</summary>
    public const string SuspiciousDueDisplayFa = "تاریخ نیازمند بررسی";

    /// <summary>
    /// OR-07.2.4 TASK 03: نمایش امن «مهلت تکلیف» برای کاربر — اگر تاریخ مشکوک باشد،
    /// به‌جای تاریخ غیرمنطقی (مثل سال شمسی ۰۷۸۴) عبارت «تاریخ نیازمند بررسی» نمایش داده می‌شود.
    /// این متد برای همهٔ صفحاتی که مهلت تکلیف را نشان می‌دهند یکسان به‌کار می‌رود.
    /// </summary>
    public static string DueDisplayFa(DateTime? dueUtc)
    {
        if (dueUtc is null) return "—";
        if (IsSuspiciousDueDate(dueUtc)) return SuspiciousDueDisplayFa;
        return SchoolYar.Domain.Services.PersianDateHelper.ToJalaliDateTimeString(dueUtc.Value);
    }

    public static string ToFa(HomeworkStatus s) => s switch
    {
        HomeworkStatus.Draft => "پیش‌نویس",
        HomeworkStatus.Scheduled => "زمان‌بندی‌شده",
        HomeworkStatus.Published => "منتشر شده",
        HomeworkStatus.Closed => "بسته",
        HomeworkStatus.Archived => "بایگانی",
        _ => s.ToString(),
    };

    public static string ToFa(SubmissionStatus s) => s switch
    {
        SubmissionStatus.NotSubmitted => "تحویل‌نشده",
        SubmissionStatus.Draft => "پیش‌نویس دانش‌آموز",
        SubmissionStatus.Submitted => "تحویل شده",
        SubmissionStatus.Late => "با تأخیر",
        SubmissionStatus.UnderReview => "در حال تصحیح",
        SubmissionStatus.ReturnedForRevision => "درخواست اصلاح",
        SubmissionStatus.Graded => "تصحیح شده",
        SubmissionStatus.PublishedResult => "نتیجه منتشر شده",
        _ => s.ToString(),
    };

    public static string ToFa(HomeworkResponseKind k) => k switch
    {
        HomeworkResponseKind.Text => "پاسخ متنی",
        HomeworkResponseKind.File => "فایل",
        HomeworkResponseKind.Image => "تصویر",
        HomeworkResponseKind.TextAndFile => "متن و فایل",
        _ => k.ToString(),
    };

    public static string BadgeClass(HomeworkStatus s) => s switch
    {
        HomeworkStatus.Published => "status-active",
        HomeworkStatus.Draft => "status-pending",
        HomeworkStatus.Scheduled => "status-info",
        HomeworkStatus.Closed => "status-danger",
        _ => "status-muted",
    };

    public static string BadgeClass(SubmissionStatus s) => s switch
    {
        SubmissionStatus.Submitted or SubmissionStatus.Graded or SubmissionStatus.PublishedResult => "status-active",
        SubmissionStatus.Late or SubmissionStatus.ReturnedForRevision => "status-danger",
        SubmissionStatus.UnderReview => "status-info",
        SubmissionStatus.Draft => "status-pending",
        _ => "status-muted",
    };
}

/// <summary>
/// OR-06.2 TASK 01: قواعد خالص «مجوز تصحیح/مدیریت تکلیف» — قابل تست، بدون EF/HTTP.
/// سیاست: (۱) تدریس واقعی جفت (درس، کلاس) در برنامهٔ هفتگی، یا (۲) تفویض صریح و مؤثر تصحیح.
/// صرف سازنده/<em>مالک</em> بودن تکلیف یا صرف حضور معلم در آن کلاس، مجوز نیست.
/// </summary>
public static class HomeworkAccessRules
{
    /// <summary>تقسیم CSV به Guid (تکرار و مقادیر تهی حذف).</summary>
    public static List<Guid> SplitIds(string? csv) =>
        string.IsNullOrWhiteSpace(csv)
            ? new List<Guid>()
            : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                 .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty)
                 .Where(g => g != Guid.Empty).Distinct().ToList();

    /// <summary>آیا معلم، جفت (درس، کلاس) این تکلیف را تدریس می‌کند؟ (تدریس واقعی طبق برنامهٔ هفتگی)</summary>
    public static bool IsTaughtByTeacher(
        Guid subjectId, IReadOnlyCollection<Guid> homeworkClassroomIds,
        IEnumerable<(Guid SubjectId, Guid ClassroomId)> taughtPairs)
        => taughtPairs.Any(p => p.SubjectId == subjectId && homeworkClassroomIds.Contains(p.ClassroomId));

    /// <summary>آیا این تفویض در تاریخ اکنون مؤثر است؟ (فعال + بدون حذف + بدون انقضا)</summary>
    public static bool IsEffective(HomeworkGradingDelegation d, DateTime utcNow)
        => d.IsActive && !d.IsDeleted && (d.ExpiresAtUtc is null || d.ExpiresAtUtc > utcNow);

    /// <summary>
    /// تصمیم نهایی مجوز مدیریت/تصحیح تکلیف برای یک معلم:
    /// تدریس واقعی جفت (درس، کلاس) یا تفویض مؤثر همین تکلیف.
    /// (مدیر/کادر خارج از این قاعده و بدون محدودیت‌اند؛ این تابع تنها برای نقش معلم است.)
    /// </summary>
    public static bool TeacherCanManageHomework(
        Guid subjectId, IReadOnlyCollection<Guid> homeworkClassroomIds,
        IEnumerable<(Guid SubjectId, Guid ClassroomId)> taughtPairs,
        IEnumerable<HomeworkGradingDelegation> delegationsForHomework, Guid teacherStaffId, DateTime utcNow)
    {
        if (IsTaughtByTeacher(subjectId, homeworkClassroomIds, taughtPairs)) return true;
        return delegationsForHomework.Any(d => d.DelegateStaffId == teacherStaffId && IsEffective(d, utcNow));
    }

    /// <summary>مجموعهٔ شناسهٔ تکالیفی که معلم می‌تواند در فهرست/شمارنده‌ها ببیند (تدریس جفت یا تفویض مؤثر).</summary>
    public static HashSet<Guid> AccessibleHomeworkIds(
        IEnumerable<(Guid Id, Guid SubjectId, string ClassroomIdsCsv)> homeworks,
        IEnumerable<(Guid SubjectId, Guid ClassroomId)> taughtPairs,
        IEnumerable<HomeworkGradingDelegation> delegations, Guid teacherStaffId, DateTime utcNow)
    {
        var pss = taughtPairs as IReadOnlyList<(Guid, Guid)> ?? taughtPairs.ToList();
        var activeDelegated = delegations.Where(d => d.DelegateStaffId == teacherStaffId && IsEffective(d, utcNow))
            .Select(d => d.HomeworkId).ToHashSet();
        var ids = new HashSet<Guid>();
        foreach (var h in homeworks)
        {
            if (activeDelegated.Contains(h.Id)) { ids.Add(h.Id); continue; }
            var cls = SplitIds(h.ClassroomIdsCsv);
            if (cls.Count > 0 && pss.Any(p => p.Item1 == h.SubjectId && cls.Contains(p.Item2))) ids.Add(h.Id);
        }
        return ids;
    }
}

/// <summary>تکلیف تعریف‌شده توسط معلم برای یک درس و یک یا چند کلاس.</summary>
public class Homework : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public string Title { get; set; } = string.Empty;
    /// <summary>شرح تکلیف (متن ساده با خط جدید).</summary>
    public string? Description { get; set; }
    public Guid SubjectId { get; set; }
    public Subject? Subject { get; set; }
    /// <summary>CSV شناسهٔ کلاس‌های مجاز.</summary>
    public string ClassroomIdsCsv { get; set; } = string.Empty;
    /// <summary>CSV شناسهٔ دانش‌آموزان منتخب (اختیاری — فقط به این افراد تخصیص می‌یابد).</summary>
    public string? SelectedStudentIdsCsv { get; set; }
    public HomeworkStatus Status { get; set; } = HomeworkStatus.Draft;
    public DateTime? ScheduledForUtc { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    /// <summary>مهلت تحویل (UTC).</summary>
    public DateTime? DueAtUtc { get; set; }
    public decimal MaxScore { get; set; } = 20m;
    public bool AllowLateSubmission { get; set; } = true;
    public bool AllowResubmission { get; set; }
    public HomeworkResponseKind ResponseKind { get; set; } = HomeworkResponseKind.TextAndFile;
    /// <summary>معیارهای ارزیابی (متن).</summary>
    public string? Rubric { get; set; }
    /// <summary>CSV لینک منابع آموزشی.</summary>
    public string? ResourceLinksCsv { get; set; }
    /// <summary>نکات عمومی منتشرشده برای کلاس پس از تصحیح.</summary>
    public string? PublicFeedback { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public Guid? PublishedByUserId { get; set; }

    public ICollection<HomeworkSubmission> Submissions { get; set; } = new List<HomeworkSubmission>();
}

/// <summary>پاسخ/تحویل یک دانش‌آموز برای یک تکلیف (یکتا به‌ازای هر تکلیف×دانش‌آموز).</summary>
/// <summary>
/// OR-06.2 TASK 01: تفویض صریح تصحیح یک تکلیف مشخص به معلمی که آن درس/کلاس را تدریس نمی‌کند.
/// فقط مدیر/کادر دارای مجوز <c>homework.grade.delegate</c> ثبت می‌کند؛ محدود به همان تکلیف،
/// دارای دلیل و تاریخ انقضای اختیاری، و قابل ابطال (Active=false). هر تغییر در Audit ثبت می‌شود.
/// صرف سازنده/<em>مالک</em> بودن تکلیف یا صرف حضور معلم در آن کلاس، مجوز تصحیح نیست.
/// </summary>
public class HomeworkGradingDelegation : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid HomeworkId { get; set; }
    public Homework? Homework { get; set; }
    /// <summary>معلم تفویض‌گیرنده (StaffMember.Id) — فقط او اجازهٔ تصحیح این تکلیف را می‌گیرد.</summary>
    public Guid DelegateStaffId { get; set; }
    public StaffMember? DelegateStaff { get; set; }
    /// <summary>کاربر تفویض‌کننده (مدیر/کادر دارای مجوز).</summary>
    public Guid DelegatedByUserId { get; set; }
    /// <summary>دلیل تفویض (اجباری — در Audit و گزارش قابل رؤیت).</summary>
    public string ReasonFa { get; set; } = string.Empty;
    /// <summary>مهلت اعتبار اختیاری؛ پس از آن تفویض مؤثر نیست.</summary>
    public DateTime? ExpiresAtUtc { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>آیا این تفویض در تاریخ جاری معتبر و مؤثر است؟</summary>
    public bool IsEffectiveAt(DateTime utcNow)
        => IsActive && !IsDeleted && (ExpiresAtUtc is null || ExpiresAtUtc > utcNow);
}

/// <summary>پاسخ/تحویل یک دانش‌آموز برای یک تکلیف (یکتا به‌ازای هر تکلیف×دانش‌آموز).</summary>
public class HomeworkSubmission : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid HomeworkId { get; set; }
    public Homework Homework { get; set; } = null!;
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;
    public SubmissionStatus Status { get; set; } = SubmissionStatus.NotSubmitted;
    /// <summary>پاسخ متنی نهایی.</summary>
    public string? TextAnswer { get; set; }
    /// <summary>پیش‌نویس ذخیره‌شدهٔ دانش‌آموز (قبل از تحویل نهایی).</summary>
    public string? DraftAnswer { get; set; }
    public DateTime? SubmittedAtUtc { get; set; }
    public DateTime? FirstSubmittedAtUtc { get; set; }
    public bool IsLate { get; set; }
    public int ResubmissionCount { get; set; }
    /// <summary>نمره ثبت‌شده توسط معلم (null تا زمان تصحیح).</summary>
    public decimal? Score { get; set; }
    /// <summary>بازخورد خصوصی به دانش‌آموز.</summary>
    public string? FeedbackPrivate { get; set; }
    public Guid? GradedByUserId { get; set; }
    public DateTime? GradedAtUtc { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime? ReturnedAtUtc { get; set; }
    public string? RevisionRequestReason { get; set; }
}

/// <summary>تاریخچهٔ رویدادهای یک ارسال (ارسال، تغییر نمره، بازخورد، درخواست اصلاح) — هرگز بازنویسی نمی‌شود.</summary>
public class HomeworkSubmissionLog : ISchoolScoped
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid HomeworkId { get; set; }
    public Guid? SubmissionId { get; set; }
    public Guid? StudentId { get; set; }
    /// <summary>نوع رویداد: Created/Submitted/Resubmitted/Graded/Feedback/Returned/Published/Note.</summary>
    public string Action { get; set; } = string.Empty;
    public string? FromStatus { get; set; }
    public string? ToStatus { get; set; }
    public decimal? ScoreFrom { get; set; }
    public decimal? ScoreTo { get; set; }
    public string? Note { get; set; }
    public Guid? UserId { get; set; }
    public DateTime AtUtc { get; set; } = DateTime.UtcNow;
}

// ===================== محتوای آموزشی =====================

public enum LearningContentStatus
{
    Draft = 0,
    Published = 1,
    Archived = 2,
}

/// <summary>محتوای آموزشی منتشرشده توسط معلم برای درس/کلاس (فصل، جلسه، جزوه، لینک).</summary>
public class LearningContent : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid SubjectId { get; set; }
    public Subject? Subject { get; set; }
    /// <summary>CSV کلاس‌های مجاز (خالی = همهٔ کلاس‌های آن درس).</summary>
    public string? ClassroomIdsCsv { get; set; }
    public string? Chapter { get; set; }
    public int? SessionNumber { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    /// <summary>CSV لینک‌های منابع/ویدئو (پردازش ویدئو سنگین انجام نمی‌شود).</summary>
    public string? MaterialLinksCsv { get; set; }
    public int OrderIndex { get; set; }
    public LearningContentStatus Status { get; set; } = LearningContentStatus.Draft;
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime? AccessEndsAtUtc { get; set; }
    public Guid? CreatedByUserId { get; set; }

    public static string ToFa(LearningContentStatus s) => s switch
    {
        LearningContentStatus.Published => "منتشر شده",
        LearningContentStatus.Archived => "بایگانی",
        _ => "پیش‌نویس",
    };
}

// ===================== کلاس مجازی (BigBlueButton و Providerهای آینده) =====================

/// <summary>نوع ارائه‌دهندهٔ سرویس کلاس مجازی.</summary>
public enum VirtualProviderKind
{
    BigBlueButton = 0,
    /// <summary>فقط برای توسعه/آزمون — شبیه‌ساز سبک بدون سرور واقعی.</summary>
    Mock = 1,
}

/// <summary>وضعیت‌های چرخهٔ حیات جلسهٔ مجازی.</summary>
public enum VirtualSessionStatus
{
    Scheduled = 0,
    /// <summary>جلسه ایجاد شده ولی معلم هنوز وارد نشده — ورود دانش‌آموزان قفل است.</summary>
    WaitingForTeacher = 1,
    Starting = 2,
    Live = 3,
    Ended = 4,
    Cancelled = 5,
    Failed = 6,
}

/// <summary>سیاست ورود به جلسه.</summary>
public enum VirtualEntryPolicy
{
    /// <summary>جلسه فقط پس از ورود معلم فعال می‌شود (پیش‌فرض امن).</summary>
    TeacherStartsMeeting = 0,
    /// <summary>ورود آزاد در بازهٔ زمان‌بندی‌شده.</summary>
    AlwaysOpen = 1,
}

/// <summary>تنظیمات سرور ارائه‌دهنده (قابل تنظیم چند سرور).</summary>
public class VirtualClassServer : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public string Title { get; set; } = string.Empty;
    public VirtualProviderKind ProviderKind { get; set; } = VirtualProviderKind.BigBlueButton;
    public string ServerUrl { get; set; } = string.Empty;
    public string? ApiEndpoint { get; set; }
    /// <summary>
    /// Shared Secret رمزنگاری‌شده (DataProtection). هرگز به Frontend، Log یا Git راه نمی‌یابد.
    /// </summary>
    public string? SharedSecretProtected { get; set; }
    public bool IsActive { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 30;
    public int? Capacity { get; set; }
    public bool RecordingsEnabled { get; set; }
    public VirtualEntryPolicy EntryPolicy { get; set; } = VirtualEntryPolicy.TeacherStartsMeeting;
    public DateTime? LastTestAtUtc { get; set; }
    public bool? LastTestOk { get; set; }
    public string? LastTestMessage { get; set; }

    public static string ToFa(VirtualProviderKind k) => k == VirtualProviderKind.Mock ? "شبیه‌ساز توسعه (Mock)" : "BigBlueButton";
    public static string ToFa(VirtualSessionStatus s) => s switch
    {
        VirtualSessionStatus.Scheduled => "زمان‌بندی‌شده",
        VirtualSessionStatus.WaitingForTeacher => "در انتظار ورود معلم",
        VirtualSessionStatus.Starting => "در حال شروع",
        VirtualSessionStatus.Live => "جریان زنده",
        VirtualSessionStatus.Ended => "پایان‌یافته",
        VirtualSessionStatus.Cancelled => "لغوشده",
        VirtualSessionStatus.Failed => "ناموفق",
        _ => s.ToString(),
    };
    public static string BadgeClass(VirtualSessionStatus s) => s switch
    {
        VirtualSessionStatus.Live => "status-active",
        VirtualSessionStatus.WaitingForTeacher or VirtualSessionStatus.Starting => "status-info",
        VirtualSessionStatus.Failed or VirtualSessionStatus.Cancelled => "status-danger",
        VirtualSessionStatus.Ended => "status-muted",
        _ => "status-pending",
    };
}

/// <summary>جلسهٔ مجازی مرتبط با مدرسه/کلاس/درس/معلم/زنگ.</summary>
public class VirtualClassSession : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid? ServerId { get; set; }
    public VirtualClassServer? Server { get; set; }
    public Guid ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }
    public Guid? SubjectId { get; set; }
    public Subject? Subject { get; set; }
    public Guid? TeacherStaffId { get; set; }
    public StaffMember? TeacherStaff { get; set; }
    public string? Title { get; set; }
    public DateTime ScheduledStartUtc { get; set; }
    public DateTime? ScheduledEndUtc { get; set; }
    public VirtualSessionStatus Status { get; set; } = VirtualSessionStatus.Scheduled;
    public VirtualProviderKind ProviderKind { get; set; } = VirtualProviderKind.Mock;
    /// <summary>شناسهٔ جلسه در سرویس خارجی.</summary>
    public string? ProviderMeetingId { get; set; }
    /// <summary>لینک ورود معلم (Moderator) — حساس؛ فقط برای معلم/مدیر مجاز نمایش داده می‌شود.</summary>
    public string? ModeratorUrl { get; set; }
    public DateTime? TeacherJoinedAtUtc { get; set; }
    /// <summary>از لحظهٔ تأیید حضور معلم، ورود دانش‌آموزان فعال می‌شود.</summary>
    public DateTime? StudentAccessOpenedAtUtc { get; set; }
    public DateTime? EndedAtUtc { get; set; }
    public string? CancelledReason { get; set; }
    public string? FailureReason { get; set; }
    public Guid? CreatedByUserId { get; set; }
}

// ===================== تقویم جامع مدرسه =====================

/// <summary>دستهٔ رویداد تقویم (رنگ و فیلتر).</summary>
public enum CalendarEventCategory
{
    ClassSchedule = 0,
    VirtualClass = 1,
    Exam = 2,
    HomeworkDeadline = 3,
    ParentMeeting = 4,
    StaffMeeting = 5,
    Trip = 6,
    Competition = 7,
    Occasion = 8,
    Holiday = 9,
    Counseling = 10,
    Cultural = 11,
    Administrative = 12,
    Custom = 13,
    /// <summary>مصاحبهٔ پذیرش (Phase 7.1.4)</summary>
    AdmissionInterview = 14,
    /// <summary>آزمون ورودی (Phase 7.1.4)</summary>
    AdmissionExam = 15,
}

public enum CalendarRecurrence
{
    None = 0,
    Daily = 1,
    Weekly = 2,
    Monthly = 3,
}

/// <summary>منبع رویداد — رویدادهای خودکار از ماژول اصلی با Dedupe منعکس می‌شوند.</summary>
public enum CalendarEventSource
{
    Manual = 0,
    Homework = 1,
    VirtualSession = 2,
    Exam = 3,
    ParentMeeting = 4,
    /// <summary>مصاحبهٔ پذیرش (Phase 7.1.4)</summary>
    AdmissionInterview = 5,
    /// <summary>آزمون ورودی (Phase 7.1.4)</summary>
    AdmissionExam = 6,
    /// <summary>استثنای ساعت‌بندی (تعطیلی/امتحانات/تغییر موقت) — OR-06 TASK 03</summary>
    BellOverride = 7,
    /// <summary>OR-08.2 TASK 04: جلسهٔ مشاوره — فقط برای کادر با عنوان عمومی (بدون افشای موضوع محرمانه)</summary>
    Counseling = 8,
}

public enum CalendarEventStatus
{
    Planned = 0,
    Cancelled = 1,
    Completed = 2,
}

/// <summary>قواعد خالص تقویم (بازگشایی تکرار، فیلتر مخاطب) — قابل تست.</summary>
public static class CalendarRules
{
    /// <summary>نمونه‌های یک رویداد تکرارشونده در بازهٔ [from, to] (میلادی/UTC).</summary>
    public static List<DateTime> ExpandOccurrences(SchoolCalendarEvent evt, DateTime fromUtc, DateTime toUtc)
    {
        var result = new List<DateTime>();
        if (evt.Recurrence == CalendarRecurrence.None)
        {
            if (evt.StartUtc >= fromUtc && evt.StartUtc <= toUtc) result.Add(evt.StartUtc);
            return result;
        }
        var step = evt.Recurrence switch
        {
            CalendarRecurrence.Daily => 1,
            CalendarRecurrence.Weekly => 7,
            CalendarRecurrence.Monthly => 30,
            _ => 1,
        };
        var cursor = evt.StartUtc;
        var horizon = evt.RecurrenceUntilUtc ?? toUtc;
        while (cursor <= toUtc && cursor <= horizon)
        {
            if (cursor >= fromUtc) result.Add(cursor);
            cursor = cursor.AddDays(step);
        }
        return result;
    }

    /// <summary>آیا رویداد برای نقش/مخاطب مشخص قابل نمایش است؟ AudienceCsv خالی = همه.
    /// کادر و کادر آموزشی همواره همهٔ رویدادها را می‌بینند (مدیریت عملیاتی).</summary>
    public static bool IsVisibleTo(SchoolCalendarEvent evt, string roleName)
    {
        if (string.IsNullOrWhiteSpace(evt.AudienceCsv)) return true;
        if (IsStaffRole(roleName)) return true;
        var parts = evt.AudienceCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Contains("All") || parts.Contains(roleName)) return true;
        // TASK 06: نام نقش دانش‌آموز «StudentRole» است اما مخاطب رویدادها «Student» به‌کار می‌برد؛ هر دو پذیرفته شوند تا رویدادهای تکلیف/کلاس مجازی برای دانش‌آموز دیده شود.
        if (roleName == Security.AppRoles.Student && parts.Contains("Student")) return true;
        return false;
    }

    /// <summary>نقش‌های اداری/آموزشی که دید کامل دارند.</summary>
    public static bool IsStaffRole(string roleName) => roleName is
        Security.AppRoles.PlatformAdmin or Security.AppRoles.SchoolAdmin or Security.AppRoles.Principal
        or Security.AppRoles.DeputyEducation or Security.AppRoles.DeputyDisciplinary or Security.AppRoles.Teacher
        or Security.AppRoles.Counselor or Security.AppRoles.FinancialOfficer or Security.AppRoles.ExecutiveStaff;

    /// <summary>
    /// OR-07.1 TASK 01: سیاست مشترک «دستهٔ رویداد مجاز برای نقش» — یک منبع برای تقویم مدرسه و پرتال‌ها.
    /// دانش‌آموز: کلاس/تکلیف/آزمون/رویداد مدرسه — معلم: تدریس/مجازی/مهلت/جلسات — والد: فرزند/جلسات/اطلاعیه.
    /// کادر و مدیر: همهٔ دسته‌ها (null).
    /// </summary>
    public static bool CategoryVisibleForRole(CalendarEventCategory category, string roleName)
    {
        CalendarEventCategory[]? allowed = roleName switch
        {
            Security.AppRoles.Student => new[]
            {
                CalendarEventCategory.ClassSchedule, CalendarEventCategory.VirtualClass, CalendarEventCategory.Exam,
                CalendarEventCategory.HomeworkDeadline, CalendarEventCategory.Occasion, CalendarEventCategory.Trip,
                CalendarEventCategory.Competition, CalendarEventCategory.ParentMeeting, CalendarEventCategory.Counseling,
            },
            Security.AppRoles.Teacher => new[]
            {
                CalendarEventCategory.ClassSchedule, CalendarEventCategory.VirtualClass, CalendarEventCategory.Exam,
                CalendarEventCategory.HomeworkDeadline, CalendarEventCategory.StaffMeeting, CalendarEventCategory.ParentMeeting,
                CalendarEventCategory.Occasion, CalendarEventCategory.Counseling,
            },
            Security.AppRoles.Parent => new[]
            {
                CalendarEventCategory.ParentMeeting, CalendarEventCategory.Occasion, CalendarEventCategory.Holiday,
                CalendarEventCategory.Exam, CalendarEventCategory.Trip, CalendarEventCategory.Competition,
            },
            _ => null, // کادر آموزشی/اداری — همهٔ دسته‌ها
        };
        return allowed is null || allowed.Contains(category);
    }

    public static string ToFa(CalendarEventCategory c) => c switch
    {
        CalendarEventCategory.ClassSchedule => "برنامهٔ کلاس",
        CalendarEventCategory.VirtualClass => "کلاس مجازی",
        CalendarEventCategory.Exam => "امتحان",
        CalendarEventCategory.HomeworkDeadline => "مهلت تکلیف",
        CalendarEventCategory.ParentMeeting => "جلسهٔ اولیا",
        CalendarEventCategory.StaffMeeting => "جلسهٔ معلمان",
        CalendarEventCategory.Trip => "اردو",
        CalendarEventCategory.Competition => "مسابقات",
        CalendarEventCategory.Occasion => "مناسبت",
        CalendarEventCategory.Holiday => "تعطیلی مدرسه",
        CalendarEventCategory.Counseling => "جلسهٔ مشاوره",
        CalendarEventCategory.Cultural => "فعالیت فرهنگی",
        CalendarEventCategory.Administrative => "جلسهٔ اداری",
        CalendarEventCategory.AdmissionInterview => "مصاحبه پذیرش",
        CalendarEventCategory.AdmissionExam => "آزمون ورودی",
        _ => "رویداد اختصاصی",
    };

    /// <summary>رنگ پیش‌فرض هر دسته (hex).</summary>
    public static string DefaultColor(CalendarEventCategory c) => c switch
    {
        CalendarEventCategory.ClassSchedule => "#4a6fa5",
        CalendarEventCategory.VirtualClass => "#6f4ab5",
        CalendarEventCategory.Exam => "#c0392b",
        CalendarEventCategory.HomeworkDeadline => "#e67e22",
        CalendarEventCategory.ParentMeeting => "#16a085",
        CalendarEventCategory.StaffMeeting => "#2980b9",
        CalendarEventCategory.Holiday => "#27ae60",
        CalendarEventCategory.Occasion => "#d35400",
        CalendarEventCategory.AdmissionInterview => "#009688",
        CalendarEventCategory.AdmissionExam => "#c0392b",
        _ => "#7f8c8d",
    };
}

/// <summary>رویداد تقویم مدرسه (شمسی، دسته‌بندی‌شده، با تکرار و یادآوری).</summary>
public class SchoolCalendarEvent : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public string Title { get; set; } = string.Empty;
    public CalendarEventCategory Category { get; set; } = CalendarEventCategory.Custom;
    public string? Description { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime? EndUtc { get; set; }
    public string? Location { get; set; }
    public string? Organizer { get; set; }
    /// <summary>CSV مخاطبان (All / Teacher / Student / Parent / Staff) — خالی = همه.</summary>
    public string AudienceCsv { get; set; } = string.Empty;
    public string? ColorHex { get; set; }
    public Guid? DocumentId { get; set; }
    public CalendarRecurrence Recurrence { get; set; } = CalendarRecurrence.None;
    public DateTime? RecurrenceUntilUtc { get; set; }
    public int? ReminderMinutes { get; set; }
    public CalendarEventStatus Status { get; set; } = CalendarEventStatus.Planned;
    public CalendarEventSource Source { get; set; } = CalendarEventSource.Manual;
    /// <summary>شناسهٔ رکورد منبع (تکلیف/جلسه/آزمون) — برای همگام‌سازی و جلوگیری از تکرار.</summary>
    public Guid? SourceId { get; set; }
    public Guid? CreatedByUserId { get; set; }
}

// ===================== کارت دانش‌آموزی =====================

/// <summary>
/// توکن تصادفیِ قابل ابطال برای QR کارت دانش‌آموزی. QR هرگز اطلاعات شخصی همراه نمی‌کند؛
/// اعتبارسنجی فقط از طریق این توکن و بدون افشای دادهٔ فردی انجام می‌شود.
/// </summary>
public class StudentCardToken : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;
    /// <summary>توکن تصادفی ۳۲ کاراکتری (Base64Url از ۲۴ بایت تصادفی).</summary>
    public string Token { get; set; } = string.Empty;
    public DateTime IssuedAtUtc { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public string? RevokedReason { get; set; }
}
public enum VirtualAttendanceRole
{
    Teacher = 0,
    Student = 1,
}

/// <summary>
/// سابقهٔ ورود/خروج. صرف کلیک روی لینک ورود «حضور قطعی» محسوب نمی‌شود؛
/// این رکورد وقتی ثبت می‌شود که سرور، ورود را پس از کنترل دسترسی تأیید کرده باشد.
/// </summary>
public class VirtualClassAttendance : ISchoolScoped
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid SessionId { get; set; }
    public Guid UserId { get; set; }
    public VirtualAttendanceRole Role { get; set; }
    public DateTime? JoinedAtUtc { get; set; }
    public DateTime? LeftAtUtc { get; set; }
    public int? DurationSeconds { get; set; }
    /// <summary>ServerSide=ورود تأییدشده توسط سرور؛ ProviderConfirmed=تأیید از API ارائه‌دهنده.</summary>
    public string Source { get; set; } = "ServerSide";
}

// ===================== ثبت‌نام و سوابق تحصیلی =====================

/// <summary>وضعیت ثبت‌نام در یک سال تحصیلی.</summary>
public enum EnrollmentStatus
{
    /// <summary>مشغول به تحصیل در آن سال</summary>
    Active = 0,
    /// <summary>منتقل شده به مدرسه/کلاس دیگر</summary>
    Transferred = 1,
    /// <summary>فارغ‌التحصیل</summary>
    Graduated = 2,
    /// <summary>انصراف</summary>
    Withdrawn = 3,
}

/// <summary>
/// سابقهٔ ثبت‌نام دانش‌آموز در یک سال تحصیلی/کلاس. اتصال مستقیم و دائمی دانش‌آموز به یک
/// کلاس باعث از بین رفتن تاریخچه تحصیلی می‌شد؛ این موجودیت تاریخچه را نگه می‌دارد و
/// فیلدهای جاری Student (Classroom/AcademicYear) به‌عنوان «وضعیت فعلی» باقی می‌مانند.
/// </summary>
public class StudentEnrollment : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;
    public Guid AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }
    public Guid? ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }
    /// <summary>پایه تحصیلی (denormalized برای گزارش‌های بین‌سالی).</summary>
    public int? GradeLevel { get; set; }
    /// <summary>تاریخ شروع (روز تقویمی).</summary>
    public DateTime EnrollmentDate { get; set; }
    /// <summary>تاریخ انتقال/خروج (null یعنی هنوز ادامه دارد).</summary>
    public DateTime? LeaveDate { get; set; }
    public EnrollmentStatus Status { get; set; } = EnrollmentStatus.Active;
    /// <summary>دلیل انتقال یا خروج.</summary>
    public string? ReasonFa { get; set; }
    /// <summary>نام مدرسه قبلی (برای سال اول).</summary>
    public string? PreviousSchoolName { get; set; }
    /// <summary>آیا این رکورد «وضعیت جاری» دانش‌آموز است؟ (فقط یکی به‌ازای هر دانش‌آموز).</summary>
    public bool IsCurrent { get; set; } = true;
    public string? Notes { get; set; }

    public static string ToFa(EnrollmentStatus s) => s switch
    {
        EnrollmentStatus.Active => "مشغول به تحصیل",
        EnrollmentStatus.Transferred => "منتقل‌شده",
        EnrollmentStatus.Graduated => "فارغ‌التحصیل",
        EnrollmentStatus.Withdrawn => "انصراف",
        _ => s.ToString(),
    };

    public static string BadgeClass(EnrollmentStatus s) => s switch
    {
        EnrollmentStatus.Active => "status-active",
        EnrollmentStatus.Transferred => "status-info",
        EnrollmentStatus.Graduated => "status-muted",
        EnrollmentStatus.Withdrawn => "status-danger",
        _ => "status-pending",
    };
}

/// <summary>قواعد خالص کامل‌بودن پرونده دانش‌آموز (درصد تکمیل — بدون EF).</summary>
public static class ProfileCompleteness
{
    /// <summary>
    /// درصد تکمیل پرونده: وزن‌دهی فیلدهای ضروری (هویت/تماس/تحصیلی) و تکمیلی.
    /// ورودی‌ها nullable هستند تا قاعده خالص و قابل تست بماند.
    /// </summary>
    /// <summary>یک قلم از چک‌لیست کامل‌بودن پرونده (Phase 6.2 §5) — برای نمایش «علتِ» درصد تکمیل.</summary>
    public sealed record CompletionItem(string Label, string Category, bool Filled, int Weight);

    /// <summary>
    /// ریزه‌کاری کامل‌بودن پرونده — منبع مشترکِ «درصد» و «جزئیات» (Phase 6.2 §5).
    /// دسته‌ها: individual / identity / contact / guardian / educational / enrollment.
    /// هم CalculatePercent و هم مودال جزئیات از همین‌جا تغذیه می‌شوند تا ناسازگار نشوند.
    /// </summary>
    public static List<CompletionItem> ComputeBreakdown(
        string? firstName, string? lastName, string? fileNumber,
        string? nationalId, DateTime? birthDate, int genderSet,
        string? fatherName, string? birthCertificateNumber,
        string? address, string? homePhoneOrMobile,
        string? guardianName, string? province, string? city,
        string? previousSchoolName, bool hasPhoto, bool hasEnrollmentHistory) => new()
    {
        new("نام", "individual", !string.IsNullOrWhiteSpace(firstName), 2),
        new("نام خانوادگی", "individual", !string.IsNullOrWhiteSpace(lastName), 2),
        new("شماره پرونده", "individual", !string.IsNullOrWhiteSpace(fileNumber), 2),
        new("کد ملی", "identity", !string.IsNullOrWhiteSpace(nationalId), 2),
        new("تاریخ تولد", "individual", birthDate is not null, 1),
        new("جنسیت", "individual", genderSet is 0 or 1, 1),
        new("نام پدر", "individual", !string.IsNullOrWhiteSpace(fatherName), 1),
        new("شماره شناسنامه", "identity", !string.IsNullOrWhiteSpace(birthCertificateNumber), 1),
        new("آدرس", "contact", !string.IsNullOrWhiteSpace(address), 1),
        new("تلفن منزل/همراه", "contact", !string.IsNullOrWhiteSpace(homePhoneOrMobile), 1),
        new("والد یا سرپرست", "guardian", !string.IsNullOrWhiteSpace(guardianName), 2),
        new("استان و شهر", "contact", !string.IsNullOrWhiteSpace(province) && !string.IsNullOrWhiteSpace(city), 1),
        new("مدرسهٔ قبلی", "educational", previousSchoolName is not null, 1), // حتی «ندارد» یک پاسخ محسوب می‌شود
        new("تصویر", "individual", hasPhoto, 1),
        new("سوابق ثبت‌نام", "enrollment", hasEnrollmentHistory, 1),
    };

    /// <summary>
    /// درصد تکمیل پرونده: از روی ComputeBreakdown محاسبه می‌شود (منبع واحد درصد و جزئیات).
    /// وزن‌دهی فیلدهای ضروری (هویت/تماس/تحصیلی) و تکمیلی — رفتار عیناً مطابق قبل.
    /// </summary>
    public static int ComputePercent(
        string? firstName, string? lastName, string? fileNumber,
        string? nationalId, DateTime? birthDate, int genderSet,
        string? fatherName, string? birthCertificateNumber,
        string? address, string? homePhoneOrMobile,
        string? guardianName, string? province, string? city,
        string? previousSchoolName, bool hasPhoto, bool hasEnrollmentHistory)
    {
        var items = ComputeBreakdown(firstName, lastName, fileNumber, nationalId, birthDate, genderSet,
            fatherName, birthCertificateNumber, address, homePhoneOrMobile, guardianName, province, city,
            previousSchoolName, hasPhoto, hasEnrollmentHistory);
        int total = items.Sum(i => i.Weight);
        int filled = items.Where(i => i.Filled).Sum(i => i.Weight);
        return total == 0 ? 0 : (int)Math.Round(filled * 100.0 / total);
    }
}