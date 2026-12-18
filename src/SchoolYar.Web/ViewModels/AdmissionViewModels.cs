using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SchoolYar.Domain.Entities;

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
}