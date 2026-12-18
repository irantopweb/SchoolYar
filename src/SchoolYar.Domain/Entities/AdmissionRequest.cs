using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>وضعیت‌های چرخه عمر درخواست پذیرش (ثبت‌نام).</summary>
/// <remarks>
/// شناسه‌های عددی وضعیت‌های قبلی (0 تا 6) حفظ شده‌اند تا دادهٔ موجود در دیتابیس بدون تغییر بماند.
/// وضعیت‌های جدید Phase 7.1 §8 با مقادیر 7 به بالا اضافه شده‌اند.
/// </remarks>
public enum AdmissionStatus
{
    Draft = 0,
    Submitted = 1,
    UnderReview = 2,
    DocumentsVerified = 3,
    Approved = 4,          // پذیرفته‌شده (Accepted)
    Enrolled = 5,          // ثبت‌نام نهایی
    Rejected = 6,
    // ===== Phase 7.1 §8 — وضعیت‌های جدید گردش کار پذیرش =====
    DocumentsIncomplete = 7,   // نقص مدارک
    AssessmentPending = 8,     // در انتظار ارزیابی/مصاحبه
    Waitlisted = 9,            // لیست انتظار
    ReadyForEnrollment = 10,   // آماده ثبت‌نام
    Withdrawn = 11,            // انصراف‌شده
}

/// <summary>
/// درخواست پذیرش/ثبت‌نام دانش‌آموز با گردش کار وضعیت.
/// گذارهای مجاز در <see cref="AdmissionWorkflow"/> تعریف شده‌اند.
/// </summary>
public class AdmissionRequest : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    public string ApplicantFirstName { get; set; } = string.Empty;
    public string ApplicantLastName { get; set; } = string.Empty;
    public string? NationalId { get; set; }
    public DateTime BirthDate { get; set; }
    public Gender Gender { get; set; }
    public GuardianRelationship GuardianRelationship { get; set; } = GuardianRelationship.Father;
    public string GuardianFullName { get; set; } = string.Empty;
    public string GuardianMobile { get; set; } = string.Empty;
    public int DesiredGrade { get; set; }
    public string? Notes { get; set; }

    public AdmissionStatus Status { get; set; } = AdmissionStatus.Draft;
    public DateTime? StatusChangedAt { get; set; }
    public Guid? StatusChangedBy { get; set; }
    /// <summary>کلاس پیشنهادی/تعیین‌شده هنگام ثبت‌نام نهایی.</summary>
    public Guid? AssignedClassroomId { get; set; }
    public Classroom? AssignedClassroom { get; set; }
    /// <summary>دانش‌آموز ایجادشده پس از ثبت‌نام نهایی.</summary>
    public Guid? StudentId { get; set; }
    public string? RejectionReason { get; set; }

    // ===== Phase 7.1.1 — فیلدهای ویزارد درخواست پذیرش =====
    /// <summary>نوع درخواست (دانش‌آموز جدید / ثبت‌نام مجدد / انتقالی).</summary>
    public AdmissionApplicationType ApplicationType { get; set; } = AdmissionApplicationType.NewStudent;

    /// <summary>نام مدرسهٔ قبلی (به‌ویژه برای دانش‌آموز انتقالی).</summary>
    public string? PreviousSchoolName { get; set; }

    /// <summary>نحوهٔ آشنایی با مدرسه.</summary>
    public string? HowHeardAboutSchool { get; set; }

    /// <summary>یادداشت داخلی کارشناس پذیرش — هرگز در اسناد قابل ارائه به خانواده نمایش داده نمی‌شود.</summary>
    public string? InternalNote { get; set; }

    // ===== Phase 7.1.2 — پروفایل ۳۶۰ متقاضی و گردش کار درخواست =====

    /// <summary>کد رهگیری یکتای درخواست (نمون: 1405-00007).</summary>
    public string? TrackingCode { get; set; }
    /// <summary>مسئول بررسی (شناسه کاربر) — هنگام ارسال یا با انتصاب صریح تعیین می‌شود.</summary>
    public Guid? ReviewerId { get; set; }
    /// <summary>برای ثبت‌نام مجدد: پروندهٔ دانش‌آموز موجود که به آن متصل است (بدون ایجاد پروندهٔ تکراری).</summary>
    public Guid? ExistingStudentId { get; set; }
    /// <summary>آخرین مرحلهٔ ذخیره‌شدهٔ ویزارد — برای ادامهٔ پیش‌نویس از فهرست پذیرش.</summary>
    public int WizardStep { get; set; } = 1;
    /// <summary>تصویر متقاضی — تا ثبت‌نام نهایی متعلق به درخواست است و سپس به پروندهٔ دانش‌آموز منتقل/کپی می‌شود.</summary>
    public string? PhotoPath { get; set; }
    /// <summary>بندانگشتی خودکار تصویر متقاضی.</summary>
    public string? PhotoThumbnailPath { get; set; }
    /// <summary>استان قبلی (انتقالی).</summary>
    public string? PreviousProvince { get; set; }
    /// <summary>شهر قبلی (انتقالی).</summary>
    public string? PreviousCity { get; set; }
    /// <summary>آخرین پایهٔ تحصیلی (انتقالی).</summary>
    public int? PreviousGrade { get; set; }
    /// <summary>سال تحصیلی قبلی (انتقالی).</summary>
    public string? PreviousAcademicYear { get; set; }
    /// <summary>علت انتقال (انتقالی).</summary>
    public string? TransferReason { get; set; }
}

/// <summary>نوع درخواست پذیرش (Phase 7.1.1 §مرحلهٔ ۱).</summary>
public enum AdmissionApplicationType
{
    /// <summary>دانش‌آموز جدید — برای اولین بار در این مدرسه ثبت‌نام می‌شود.</summary>
    NewStudent = 0,
    /// <summary>ثبت‌نام مجدد — دانش‌آموز فعلی مدرسه که دوباره ثبت‌نام می‌کند.</summary>
    ReEnrollment = 1,
    /// <summary>دانش‌آموز انتقالی — از مدرسهٔ دیگری منتقل شده است.</summary>
    Transfer = 2,
}

/// <summary>قواعد نمایشی نوع درخواست پذیرش.</summary>
public static class AdmissionApplicationTypeRules
{
    public static string ToFa(AdmissionApplicationType type) => type switch
    {
        AdmissionApplicationType.NewStudent => "دانش‌آموز جدید",
        AdmissionApplicationType.ReEnrollment => "ثبت‌نام مجدد",
        AdmissionApplicationType.Transfer => "دانش‌آموز انتقالی",
        _ => type.ToString(),
    };
}

/// <summary>
/// ماشین حالت گردش کار پذیرش؛ قواعد گذار خالص و قابل تست هستند.
/// </summary>
public static class AdmissionWorkflow
{
    private static readonly Dictionary<AdmissionStatus, AdmissionStatus[]> Allowed = new()
    {
        [AdmissionStatus.Draft] = new[] { AdmissionStatus.Submitted, AdmissionStatus.Rejected },
        [AdmissionStatus.Submitted] = new[] { AdmissionStatus.UnderReview, AdmissionStatus.DocumentsIncomplete, AdmissionStatus.Rejected, AdmissionStatus.Withdrawn },
        [AdmissionStatus.UnderReview] = new[] { AdmissionStatus.DocumentsIncomplete, AdmissionStatus.DocumentsVerified, AdmissionStatus.AssessmentPending, AdmissionStatus.Rejected, AdmissionStatus.Withdrawn },
        [AdmissionStatus.DocumentsIncomplete] = new[] { AdmissionStatus.DocumentsVerified, AdmissionStatus.UnderReview, AdmissionStatus.Rejected, AdmissionStatus.Withdrawn },
        [AdmissionStatus.DocumentsVerified] = new[] { AdmissionStatus.AssessmentPending, AdmissionStatus.Approved, AdmissionStatus.Rejected, AdmissionStatus.Withdrawn },
        [AdmissionStatus.AssessmentPending] = new[] { AdmissionStatus.Approved, AdmissionStatus.Waitlisted, AdmissionStatus.Rejected, AdmissionStatus.Withdrawn },
        [AdmissionStatus.Waitlisted] = new[] { AdmissionStatus.Approved, AdmissionStatus.ReadyForEnrollment, AdmissionStatus.Rejected, AdmissionStatus.Withdrawn },
        [AdmissionStatus.Approved] = new[] { AdmissionStatus.ReadyForEnrollment, AdmissionStatus.Enrolled, AdmissionStatus.Rejected, AdmissionStatus.Withdrawn },
        [AdmissionStatus.ReadyForEnrollment] = new[] { AdmissionStatus.Enrolled, AdmissionStatus.Waitlisted, AdmissionStatus.Rejected },
        [AdmissionStatus.Enrolled] = Array.Empty<AdmissionStatus>(),
        [AdmissionStatus.Rejected] = Array.Empty<AdmissionStatus>(),
        [AdmissionStatus.Withdrawn] = Array.Empty<AdmissionStatus>(),
    };

    public static bool CanTransition(AdmissionStatus from, AdmissionStatus to)
        => Allowed.TryGetValue(from, out var targets) && targets.Contains(to);

    public static IReadOnlyCollection<AdmissionStatus> AllowedTargets(AdmissionStatus from)
        => Allowed.TryGetValue(from, out var targets) ? targets : Array.Empty<AdmissionStatus>();

    /// <summary>
    /// بررسی شرایط لازم هر گذار؛ خطاهای کسب‌وکاری فارسی برمی‌گرداند.
    /// </summary>
    public static IReadOnlyList<string> ValidateTransition(AdmissionRequest request, AdmissionStatus to, Guid? actingClassroomId)
    {
        var errors = new List<string>();
        if (!CanTransition(request.Status, to))
            errors.Add($"گذار از وضعیت «{ToFa(request.Status)}» به «{ToFa(to)}» مجاز نیست.");

        if (to == AdmissionStatus.Enrolled)
        {
            if (actingClassroomId is null || actingClassroomId == Guid.Empty)
                errors.Add("برای ثبت‌نام نهایی، کلاس باید تعیین شود.");
            if (string.IsNullOrWhiteSpace(request.NationalId) && request.BirthDate == default)
                errors.Add("اطلاعات هویتی متقاضی کامل نیست.");
        }

        if (to == AdmissionStatus.Rejected && string.IsNullOrWhiteSpace(request.RejectionReason))
            errors.Add("برای رد درخواست، ذکر دلیل الزامی است.");

        return errors;
    }

    public static string ToFa(AdmissionStatus status) => status switch
    {
        AdmissionStatus.Draft => "پیش‌نویس",
        AdmissionStatus.Submitted => "ارسال‌شده",
        AdmissionStatus.UnderReview => "در حال بررسی",
        AdmissionStatus.DocumentsVerified => "مدارک تأییدشده",
        AdmissionStatus.Approved => "پذیرفته‌شده",
        AdmissionStatus.Enrolled => "ثبت‌نام نهایی",
        AdmissionStatus.Rejected => "رد شده",
        AdmissionStatus.DocumentsIncomplete => "نقص مدارک",
        AdmissionStatus.AssessmentPending => "در انتظار ارزیابی",
        AdmissionStatus.Waitlisted => "لیست انتظار",
        AdmissionStatus.ReadyForEnrollment => "آماده ثبت‌نام",
        AdmissionStatus.Withdrawn => "انصراف‌شده",
        _ => status.ToString(),
    };
}