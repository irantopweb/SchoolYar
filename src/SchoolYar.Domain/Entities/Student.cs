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
    /// <summary>لینک به حساب کاربری دانش‌آموز (ورود به پنل دانش‌آموز).</summary>
    public Guid? UserId { get; set; }
    public StudentStatus Status { get; set; } = StudentStatus.Pending;

    public Guid? AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }
    public Guid? ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }

    public ICollection<StudentGuardian> GuardianLinks { get; set; } = new List<StudentGuardian>();
}