using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

public enum StudentStatus
{
    /// <summary>در انتظار پذیرش نهایی</summary>
    Pending = 0,
    /// <summary>مشغول به تحصیل</summary>
    Active = 1,
    /// <summary>منتقل‌شده به مدرسه دیگر</summary>
    Transferred = 2,
    /// <summary>فارغ‌التحصیل</summary>
    Graduated = 3,
    /// <summary>مرگ</summary>
    Deceased = 4,
    /// <summary>انصراف</summary>
    Withdrawn = 5,
    /// <summary>ترک تحصیل (Phase 6)</summary>
    DroppedOut = 6,
    /// <summary>بایگانی‌شده (Phase 6)</summary>
    Archived = 7,
}

public enum Gender
{
    Male = 0,
    Female = 1,
}

/// <summary>دانش‌آموز و پرونده تحصیلی.</summary>
public class Student : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }

    /// <summary>شماره پرونده (یکت) درون مدرسه.</summary>
    public string FileNumber { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? NationalId { get; set; }
    public DateTime BirthDate { get; set; }
    public Gender Gender { get; set; }
    public string? BirthPlace { get; set; }
    public string? Address { get; set; }
    public string? PhotoPath { get; set; }
    /// <summary>تصویر بندانگشتی (thumbnail) — تولید خودکار هنگام آپلود.</summary>
    public string? PhotoThumbnailPath { get; set; }

    // ---------- Phase 3: فیلدهای هویتی/تماس/تکمیلی پرونده ----------
    public string? FatherName { get; set; }
    public string? MotherName { get; set; }
    public string? BirthCertificateNumber { get; set; }
    public string? BirthCertificateIssuingPlace { get; set; }
    /// <summary>تابعیت (پیش‌فرض: ایران).</summary>
    public string Citizenship { get; set; } = "ایران";
    /// <summary>شناسه جایگزین برای اتباع (به‌جای کد ملی).</summary>
    public string? ForeignIdNumber { get; set; }
    public string? HomePhone { get; set; }
    public string? Mobile { get; set; }
    public string? PostalCode { get; set; }
    public string? Province { get; set; }
    public string? City { get; set; }
    /// <summary>اطلاعات تماس اضطراری.</summary>
    public string? EmergencyContactName { get; set; }
    public string? EmergencyContactPhone { get; set; }
    public string? EmergencyContactRelationship { get; set; }
    /// <summary>تاریخ ثبت‌نام جاری (روز تقویمی).</summary>
    public DateTime? EnrollmentDate { get; set; }
    /// <summary>مدرسه قبلی (Phase 6 — سوابق آموزشی)</summary>
    public string? PreviousSchool { get; set; }
    /// <summary>توضیحات ضروری پرونده.</summary>
    public string? Notes { get; set; }
    /// <summary>لینک به حساب کاربری دانش‌آموز (ورود به پنل دانش‌آموز).</summary>
    public Guid? UserId { get; set; }
    public StudentStatus Status { get; set; } = StudentStatus.Pending;

    public Guid? AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }
    public Guid? ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }

    public ICollection<StudentGuardian> GuardianLinks { get; set; } = new List<StudentGuardian>();
}