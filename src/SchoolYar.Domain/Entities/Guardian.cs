using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

public enum GuardianRelationship
{
    Father = 0,
    Mother = 1,
    Grandfather = 2,
    Grandmother = 3,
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
}