using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Web.ViewModels;

public class StudentListRow
{
    public Guid Id { get; set; }
    public string FileNumber { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? NationalId { get; set; }
    public string BirthDateJalali { get; set; } = string.Empty;
    public string GenderFa { get; set; } = string.Empty;
    public string StatusFa { get; set; } = string.Empty;
    public string? ClassName { get; set; }
    public string? PhotoPath { get; set; }
    /// <summary>پایه (GradeLevel) برای نمایش و فیلتر (Phase 6).</summary>
    public int GradeLevel { get; set; }
    public string GradeName { get; set; } = string.Empty;
    /// <summary>آیا پرونده ناقص است؟ (فیلدهای کلیدی خالی) (Phase 6).</summary>
    public bool FileIncomplete { get; set; }
    public string PhotoUrl => string.IsNullOrEmpty(PhotoPath)
        ? "/images/default-avatar.svg"
        : $"/Files/Photo?ownerType=Student&ownerId={Id}&thumb=true";
}

/// <summary>آیتم تایم‌لاین فعالیت‌های دانش‌آموز (Phase 6 — نمای کلی).</summary>
public sealed record StudentActivityItem(string Icon, string Title, string Description, DateTime Date, string? Detail, string Url);

/// <summary>نقطه روند نمرات بر اساس ماه شمسی (Phase 6 — نمودار).</summary>
public sealed record GradeTrendPoint(int Month, string MonthFa, double Avg);

/// <summary>ردیف آخرین نمره (Phase 6 — جدول).</summary>
public sealed record LatestGradeRow(string Subject, string ExamTitle, string TypeFa, decimal Score, decimal Max, string DateJalali, string? Comment);

public class StudentFormViewModel
{
    public Guid? Id { get; set; }

    // ---------- بخش ۱: مشخصات فردی ----------
    [Required(ErrorMessage = "شماره پرونده الزامی است.")]
    [StringLength(30)]
    [Display(Name = "شماره پرونده")]
    public string FileNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام الزامی است.")]
    [StringLength(100)]
    [Display(Name = "نام")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام خانوادگی الزامی است.")]
    [StringLength(100)]
    [Display(Name = "نام خانوادگی")]
    public string LastName { get; set; } = string.Empty;

    [Required(ErrorMessage = "جنسیت را انتخاب کنید.")]
    [Display(Name = "جنسیت")]
    public Gender Gender { get; set; }

    [Display(Name = "تصویر (base64 برش‌خورده از ویجت)")]
    public string? PhotoDataUrl { get; set; }

    [Display(Name = "حذف تصویر")]
    public string? RemovePhoto { get; set; }

    // ---------- بخش ۲: هویتی و شناسنامه‌ای ----------
    [RegularExpression(@"^\d{10}$", ErrorMessage = "کد ملی باید ۱۰ رقم باشد.")]
    [Display(Name = "کد ملی")]
    public string? NationalId { get; set; }

    [Required(ErrorMessage = "تاریخ تولد الزامی است.")]
    [Display(Name = "تاریخ تولد (شمسی)")]
    public string BirthDateJalali { get; set; } = string.Empty;

    [Display(Name = "نام پدر")]
    [StringLength(100)]
    public string? FatherName { get; set; }

    [Display(Name = "نام مادر")]
    [StringLength(100)]
    public string? MotherName { get; set; }

    [Display(Name = "شماره شناسنامه")]
    [StringLength(30)]
    public string? BirthCertificateNumber { get; set; }

    [Display(Name = "محل صدور شناسنامه")]
    [StringLength(100)]
    public string? BirthCertificateIssuingPlace { get; set; }

    [Display(Name = "محل تولد")]
    [StringLength(100)]
    public string? BirthPlace { get; set; }

    [Display(Name = "تابعیت")]
    [StringLength(50)]
    public string Citizenship { get; set; } = "ایران";

    [Display(Name = "شناسه جایگزین ( اتباع )")]
    [StringLength(50)]
    public string? ForeignIdNumber { get; set; }

    // ---------- بخش ۳: تماس و محل سکونت ----------
    [Display(Name = "تلفن منزل")]
    [StringLength(20)]
    public string? HomePhone { get; set; }

    [Display(Name = "تلفن همراه")]
    [StringLength(20)]
    public string? Mobile { get; set; }

    [Display(Name = "استان")]
    [StringLength(50)]
    public string? Province { get; set; }

    [Display(Name = "شهر")]
    [StringLength(50)]
    public string? City { get; set; }

    [Display(Name = "آدرس")]
    [StringLength(500)]
    public string? Address { get; set; }

    [Display(Name = "کد پستی")]
    [StringLength(20)]
    public string? PostalCode { get; set; }

    // ---------- بخش ۵: تماس اضطراری ----------
    [Display(Name = "نام تماس اضطراری")]
    [StringLength(100)]
    public string? EmergencyContactName { get; set; }

    [Display(Name = "تلفن اضطراری")]
    [StringLength(20)]
    public string? EmergencyContactPhone { get; set; }

    [Display(Name = "نسبت تماس اضطراری")]
    [StringLength(50)]
    public string? EmergencyContactRelationship { get; set; }

    // ---------- بخش ۶: ثبت‌نام و وضعیت آموزشی ----------
    [Display(Name = "سال تحصیلی")]
    public Guid? AcademicYearId { get; set; }

    [Display(Name = "کلاس")]
    public Guid? ClassroomId { get; set; }

    [Required(ErrorMessage = "وضعیت الزامی است.")]
    [Display(Name = "وضعیت")]
    public StudentStatus Status { get; set; } = StudentStatus.Pending;

    [Display(Name = "تاریخ ثبت‌نام (شمسی)")]
    public string EnrollmentDateJalali { get; set; } = string.Empty;

    /// <summary>مدرسهٔ قبلی (Phase 6 — سوابق آموزشی).</summary>
    [StringLength(200)]
    [Display(Name = "مدرسهٔ قبلی")]
    public string? PreviousSchool { get; set; }

    // ---------- بخش ۸: تکمیلی ----------
    [Display(Name = "توضیحات ضروری پرونده")]
    [StringLength(1000)]
    public string? Notes { get; set; }

    // ---------- نمایشی (فقط خواندنی) ----------
    public bool HasPhoto { get; set; }
    public string GuardianSummary { get; set; } = string.Empty;
    public int DocumentCount { get; set; }

    public List<SelectListItem> YearOptions { get; set; } = [];
    public List<SelectListItem> ClassroomOptions { get; set; } = [];
    public List<ClassroomOption> ClassroomOptionsMeta { get; set; } = [];
    public List<SelectListItem> StatusOptions { get; set; } = [];

    /// <summary>توکن هم‌زمانی برای کنترل تعارض ویرایش (بند 03.09).</summary>
    public string? RowVersionToken { get; set; }
}

/// <summary>گزینهٔ کلاس با متادیتا (برای وابستگی‌سازی سال→پایه→کلاس در فرم).</summary>
public sealed record ClassroomOption(Guid Id, string Name, int GradeLevel, Guid? YearId);

public class StudentDetailViewModel
{
    public required Student Student { get; init; }
    public required List<(Guardian Guardian, GuardianRelationship Relationship, bool IsPrimary)> Guardians { get; init; }
    public required List<AuditLog> AuditHistory { get; init; }
    public string RowVersionToken { get; set; } = string.Empty;
}