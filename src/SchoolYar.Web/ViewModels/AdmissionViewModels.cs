using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SchoolYar.Domain.Entities;
using SchoolYar.Web.Services;

namespace SchoolYar.Web.ViewModels;

public class AdmissionListRow
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string GuardianName { get; set; } = string.Empty;
    public string GuardianMobile { get; set; } = string.Empty;
    public int DesiredGrade { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string StatusKey { get; set; } = string.Empty;
    public string CreatedAtJalali { get; set; } = string.Empty;
    // ===== Phase 7.1 §3 — ستون‌های شبکه حرفه‌ای =====
    public string Initials { get; set; } = string.Empty;      // حروف اول نام برای آواتار
    public string GradeFa { get; set; } = string.Empty;        // پایه درخواستی (فارسی)
    public string BadgeClass { get; set; } = "status-pending"; // کلاس رنگ badge وضعیت
    public string NextActionFa { get; set; } = string.Empty;   // اقدام بعدی پیشنهادی
    public string StatusIcon { get; set; } = "bi-circle";      // آیکن وضعیت
    /// <summary>آیا پیش‌نویس است (برای لینک «ادامه» در فهرست) — Phase 7.1.2.</summary>
    public bool IsDraft { get; set; }
}

/// <summary>شاخص‌های مدیریتی پذیرش برای کارت‌های داشبورد (Phase 7.1 §2).</summary>
public class AdmissionKpi
{
    public int Total { get; set; }
    public int UnderReview { get; set; }
    public int DocumentsIncomplete { get; set; }
    public int Enrolled { get; set; }
}

public class AdmissionFormViewModel
{
    [Required(ErrorMessage = "نام متقاضی الزامی است.")]
    [Display(Name = "نام")]
    public string ApplicantFirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام خانوادگی الزامی است.")]
    [Display(Name = "نام خانوادگی")]
    public string ApplicantLastName { get; set; } = string.Empty;

    [RegularExpression(@"^\d{10}$", ErrorMessage = "کد ملی باید ۱۰ رقم باشد.")]
    [Display(Name = "کد ملی")]
    public string? NationalId { get; set; }

    [Required(ErrorMessage = "تاریخ تولد الزامی است.")]
    [Display(Name = "تاریخ تولد (شمسی)")]
    public string BirthDateJalali { get; set; } = string.Empty;

    [Display(Name = "جنسیت")]
    public Gender Gender { get; set; }

    [Display(Name = "نسبت با متقاضی")]
    public GuardianRelationship GuardianRelationship { get; set; } = GuardianRelationship.Father;

    [Required(ErrorMessage = "نام سرپرست الزامی است.")]
    [Display(Name = "نام سرپرست")]
    public string GuardianFullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "موبایل سرپرست الزامی است.")]
    [RegularExpression(@"^09\d{9}$", ErrorMessage = "شماره همراه معتبر نیست. مثال: 09121234567")]
    [Display(Name = "موبایل سرپرست")]
    public string GuardianMobile { get; set; } = string.Empty;

    [Range(1, 12, ErrorMessage = "پایه باید بین ۱ تا ۱۲ باشد.")]
    [Display(Name = "پایه تحصیلی درخواستی")]
    public int DesiredGrade { get; set; } = 7;

    [Display(Name = "سال تحصیلی")]
    public Guid? AcademicYearId { get; set; }

    [Display(Name = "یادداشت")]
    [StringLength(1000)]
    public string? Notes { get; set; }

    public List<SelectListItem> YearOptions { get; set; } = [];

    // ===== Phase 7.1.1 — فیلدهای ویزارد شش‌مرحله‌ای درخواست پذیرش =====
    [Display(Name = "نوع درخواست")]
    public AdmissionApplicationType ApplicationType { get; set; } = AdmissionApplicationType.NewStudent;

    [StringLength(200)]
    [Display(Name = "مدرسهٔ قبلی")]
    public string? PreviousSchoolName { get; set; }

    [StringLength(200)]
    [Display(Name = "نحوهٔ آشنایی با مدرسه")]
    public string? HowHeardAboutSchool { get; set; }

    [StringLength(1000)]
    [Display(Name = "یادداشت داخلی کارشناس")]
    public string? InternalNote { get; set; }

    /// <summary>پیش‌نمایش چک‌لیست مدارک بر اساس انواع مدرک تعریف‌شدهٔ مدرسه — مرحلهٔ ۴ ویزارد.</summary>
    public List<AdmissionDocChecklistItem> DocumentChecklist { get; set; } = [];

    // ===== Phase 7.1.2 — فیلدهای تکمیل‌کنندهٔ ویزارد شش‌مرحله‌ای =====

    /// <summary>شناسهٔ درخواست در حال ویرایش — null یعنی درخواست جدید.</summary>
    public Guid? Id { get; set; }
    public bool IsNew => Id is null;

    /// <summary>مرحلهٔ شروع ویزارد (ادامهٔ پیش‌نویس از آخرین مرحلهٔ ذخیره‌شده).</summary>
    public int StartStep { get; set; } = 1;

    // --- ثبت‌نام مجدد: اتصال به پروندهٔ دانش‌آموز موجود ---
    public Guid? ExistingStudentId { get; set; }
    public string? ExistingStudentFileNumber { get; set; }
    public string? ExistingStudentName { get; set; }
    public string? ExistingStudentClassName { get; set; }
    public string? ExistingStudentYearTitle { get; set; }
    public string? ExistingStudentNationalIdMasked { get; set; }
    public string? ExistingStudentBirthDateJalali { get; set; }
    public int? ExistingStudentGrade { get; set; }
    /// <summary>پایهٔ پیشنهادی برای سال جدید (آخرین پایه + ۱).</summary>
    public int? SuggestedGrade { get; set; }
    public List<EnrollmentHistoryItem> EnrollmentHistory { get; set; } = [];

    /// <summary>سرپرستان اضافی (جزء سرپرست اصلی) — مرحلهٔ ۳.</summary>
    public List<AdmissionGuardianInput> Guardians { get; set; } = [];

    // --- فیلدهای دانش‌آموز انتقالی ---
    public string? PreviousProvince { get; set; }
    public string? PreviousCity { get; set; }
    public int? PreviousGrade { get; set; }
    public string? PreviousAcademicYear { get; set; }
    public string? TransferReason { get; set; }

    // --- تصویر متقاضی (ویجت تصویر مشترک photo-widget) ---
    public string? PhotoDataUrl { get; set; }
    public string? RemovePhoto { get; set; }
    public bool HasPhoto { get; set; }

    /// <summary>پایه‌های واقعی مدرسه در سال تحصیلی انتخاب‌شده (از کلاس‌های فعال).</summary>
    public List<int> AvailableGrades { get; set; } = [];
}

/// <summary>یک سرپرست اضافی در فرم پذیرش (Phase 7.1.2).</summary>
public sealed class AdmissionGuardianInput
{
    public Guid? GuardianId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Mobile { get; set; } = string.Empty;
    public GuardianRelationship Relationship { get; set; } = GuardianRelationship.Father;
    public int ContactPriority { get; set; } = 0;
    public bool IsEmergency { get; set; }
    public string? Notes { get; set; }
}

/// <summary>یک سابقهٔ ثبت‌نام دانش‌آموز (نمایش در ثبت‌نام مجدد).</summary>
public sealed class EnrollmentHistoryItem
{
    public string YearTitle { get; set; } = string.Empty;
    public string? ClassName { get; set; }
    public int? GradeLevel { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string DateJalali { get; set; } = string.Empty;
}

/// <summary>یک ردیف از چک‌لیست مدارک در ویزارد پذیرش (Phase 7.1.1).</summary>
public sealed class AdmissionDocChecklistItem
{
    public string Name { get; set; } = string.Empty;
    public string CategoryFa { get; set; } = string.Empty;
    public bool IsRequired { get; set; }
}

public class AdmissionDetailViewModel
{
    public required AdmissionRequest Request { get; init; }
    public required List<AuditLog> AuditHistory { get; init; }
    public required List<SelectListItem> AllowedTransitions { get; init; }
    public required List<SelectListItem> ClassroomOptions { get; init; }

    // ===== Phase 7.1.2 — پروفایل ۳۶۰ متقاضی =====
    /// <summary>URL تصویر متقاضی (null یعنی بدون تصویر).</summary>
    public string? PhotoUrl { get; set; }
    public string Initials { get; set; } = string.Empty;
    public string TrackingCode { get; set; } = "—";
    public string ApplicationTypeFa { get; set; } = string.Empty;
    public string GradeFa { get; set; } = string.Empty;
    public string YearTitle { get; set; } = string.Empty;
    public string ReviewerName { get; set; } = "تعیین‌نشده";
    /// <summary>درصد تکمیل اطلاعات درخواست.</summary>
    public int InfoCompletionPercent { get; set; }
    /// <summary>درصد تکمیل مدارک الزامی (تأییدشده از کلِ الزامیِ قابل اعمال).</summary>
    public int DocCompletionPercent { get; set; }
    public int RequiredDocCount { get; set; }
    public int ApprovedRequiredDocCount { get; set; }
    public List<string> Deficiencies { get; set; } = [];
    public List<AdmissionStageView> Stages { get; set; } = [];
    public List<AdmissionDocRow> DocRows { get; set; } = [];
    public bool HasDocTypes { get; set; }
    public bool CanManageDocTypes { get; set; }
    public bool CanReviewDocs { get; set; }
    public string PrimaryGuardianDisplay { get; set; } = string.Empty;
    public List<AdmissionGuardianRow> GuardianRows { get; set; } = [];
    public List<AdmissionNoteRow> NoteRows { get; set; } = [];
    public List<TimelineEventView> Timeline { get; set; } = [];
    public List<string> RecentActivity { get; set; } = [];
    public string NextActionFa { get; set; } = string.Empty;
    public string? NextActionUrl { get; set; }
    public string WaitingFa { get; set; } = string.Empty;
    public List<string> Alerts { get; set; } = [];
    public bool CanEdit { get; set; }
    /// <summary>شناسهٔ پروندهٔ دانش‌آموز در صورت ثبت‌نام نهایی یا اتصال.</summary>
    public Guid? StudentLink { get; set; }
    public string? StudentFileNumber { get; set; }

    // ===== Phase 7.1.3 — ظرفیت، تخصیص کلاس و آمادگی ثبت‌نام نهایی =====
    /// <summary>کارت‌های کلاس قابل تخصیص (پایه و سال درخواست).</summary>
    public List<ClassAssignmentCard> ClassCards { get; set; } = [];
    /// <summary>چک‌لیست «کنترل شرایط ثبت‌نام نهایی».</summary>
    public List<ReadinessCheckItem> ReadinessChecks { get; set; } = [];
    /// <summary>آیا همهٔ شروط الزامی ثبت‌نام نهایی معتبرند؟ (دکمه ثبت‌نام فقط در این صورت فعال)</summary>
    public bool CanFinalEnroll { get; set; }
    public List<WaitlistRow> WaitlistEntries { get; set; } = [];
    public List<ReservationRow> Reservations { get; set; } = [];
    public bool CanManageCapacity { get; set; }
    public string? AssignedClassroomName { get; set; }
}

/// <summary>یک مرحله از Stepper گردش کار پذیرش (Phase 7.1.2 §3).</summary>
public sealed class AdmissionStageView
{
    public string Name { get; set; } = string.Empty;
    public string StateFa { get; set; } = string.Empty;
    public string StateClass { get; set; } = "stage-waiting";
    public string Icon { get; set; } = "bi-circle";
}

/// <summary>ردیف چک‌لیست مدارک درخواست (Phase 7.1.2 §6).</summary>
public sealed class AdmissionDocRow
{
    public Guid? DocumentTypeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string CategoryFa { get; set; } = string.Empty;
    public bool IsRequired { get; set; }
    public Guid? DocumentId { get; set; }
    public bool HasFile { get; set; }
    public string StatusFa { get; set; } = "دریافت نشده";
    public string StatusClass { get; set; } = "status-muted";
    public string? ReceivedJalali { get; set; }
    public string? ValidatedJalali { get; set; }
    public string? ReviewerName { get; set; }
    public string? Reason { get; set; }
    public bool IsPreviewable { get; set; }
}

/// <summary>ردیف سرپرست در پروندهٔ ۳۶۰ (Phase 7.1.2).</summary>
public sealed class AdmissionGuardianRow
{
    public string Name { get; set; } = string.Empty;
    public string RelationshipFa { get; set; } = string.Empty;
    public string Mobile { get; set; } = string.Empty;
    public bool IsPrimary { get; set; }
    public bool IsEmergency { get; set; }
    public int ContactPriority { get; set; }
    public bool LinkedToGuardian { get; set; }
    public string SourceFa { get; set; } = string.Empty;
}

/// <summary>ردیف یادداشت کارشناس پذیرش (Phase 7.1.2 §7).</summary>
public sealed class AdmissionNoteRow
{
    public Guid Id { get; set; }
    public string Text { get; set; } = string.Empty;
    public string TypeFa { get; set; } = string.Empty;
    public string PriorityFa { get; set; } = string.Empty;
    public string FollowUpFa { get; set; } = string.Empty;
    public string? NextFollowUpJalali { get; set; }
    public string AuthorName { get; set; } = string.Empty;
    public string CreatedJalali { get; set; } = string.Empty;
    public bool IsInternal { get; set; }
}

/// <summary>رویداد Timeline تاریخچهٔ درخواست (Phase 7.1.2 §8).</summary>
public sealed class TimelineEventView
{
    public string TimeJalali { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string TitleFa { get; set; } = string.Empty;
    public string Icon { get; set; } = "bi-circle";
}