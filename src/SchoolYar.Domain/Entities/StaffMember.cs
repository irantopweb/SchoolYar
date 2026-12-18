using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

public enum StaffPosition
{
    Teacher = 0,
    DeputyEducation = 1,
    DeputyDisciplinary = 2,
    Counselor = 3,
    FinancialOfficer = 4,
    ExecutiveStaff = 5,
    DeputyPrincipal = 6,
    Principal = 7,
    HealthStaff = 8,
    Librarian = 9,
}

/// <summary>پرونده کارکنان/معلمان مدرسه، متصل به حساب کاربری.</summary>
public class StaffMember : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    /// <summary>شناسه حساب کاربری مرتبط (Nullable تا استخدام بدون حساب هم ممکن باشد).</summary>
    public Guid? UserId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? NationalId { get; set; }
    public StaffPosition Position { get; set; }
    public string Mobile { get; set; } = string.Empty;
    public DateTime? HireDate { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// حداکثر زنگ تدریس در هفته (ظرفیت). null یعنی از پیش‌فرض سامانه
    /// (مقدار پیش‌فرض در لایهٔ موتور زمان‌بندی اعمال می‌شود) استفاده گردد.
    /// </summary>
    public int? MaxTeachingPeriods { get; set; }

    // ---------- Phase 3: پرونده جامع کارکنان ----------
    /// <summary>تصویر پرسنلی.</summary>
    public string? PhotoPath { get; set; }
    public string? PhotoThumbnailPath { get; set; }
    /// <summary>شماره پرسنلی.</summary>
    public string? PersonnelNumber { get; set; }
    /// <summary>مدرک تحصیلی.</summary>
    public string? EducationDegree { get; set; }
    /// <summary>رشته تحصیلی.</summary>
    public string? EducationField { get; set; }
    /// <summary>تخصص‌ها (متن آزاد).</summary>
    public string? Specialties { get; set; }
    public DateTime? BirthDate { get; set; }
    public string? Email { get; set; }
    /// <summary>سوابق همکاری/توضیحات حرفه‌ای.</summary>
    public string? WorkHistoryNotes { get; set; }
}