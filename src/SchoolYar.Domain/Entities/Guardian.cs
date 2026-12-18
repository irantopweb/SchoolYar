using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

public enum GuardianRelationship
{
    Father = 0,
    Mother = 1,
    Grandfather = 2,
    Grandmother = 3,
    /// <summary>قیم قانونی (Phase 6)</summary>
    LegalGuardian = 5,
    /// <summary>سرپرست (Phase 6)</summary>
    Custodian = 6,
    Other = 4,
}

/// <summary>والد/سرپرست دانش‌آموز.</summary>
public class Guardian : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }

    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? NationalId { get; set; }
    public string Mobile { get; set; } = string.Empty;
    public string? Occupation { get; set; }
    public string? Address { get; set; }
    public string? Email { get; set; }
    /// <summary>لینک به حساب کاربری والد (ورود به پنل والدین).</summary>
    public Guid? UserId { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<StudentGuardian> StudentLinks { get; set; } = new List<StudentGuardian>();
}

/// <summary>رابطه دانش‌آموز با والد/سرپرست.</summary>
public class StudentGuardian : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;
    public Guid GuardianId { get; set; }
    public Guardian Guardian { get; set; } = null!;
    public GuardianRelationship Relationship { get; set; }
    /// <summary>آیا سرپرست اصلی (اولویت تماس) است؟</summary>
    public bool IsPrimary { get; set; }

    // ---------- Phase 3: مجوزها و تنظیمات ارتباطی والدین ----------
    /// <summary>اولویت تماس (عدد کمتر = اولویت بالاتر).</summary>
    public int ContactPriority { get; set; } = 0;
    /// <summary>دریافت اعلان‌ها (پیش‌فرض: فعال).</summary>
    public bool IsNotificationEnabled { get; set; } = true;
    /// <summary>دسترسی به اطلاعات آموزشی فرزند.</summary>
    public bool CanViewEducation { get; set; } = true;
    /// <summary>دسترسی به اطلاعات مالی فرزند.</summary>
    public bool CanViewFinance { get; set; }
    /// <summary>مجوز تحویل گرفتن دانش‌آموز.</summary>
    public bool CanPickup { get; set; }
    /// <summary>توضیح مجوز تحویل (مثلاً «فقط با کارت»).</summary>
    public string? PickupNote { get; set; }
}