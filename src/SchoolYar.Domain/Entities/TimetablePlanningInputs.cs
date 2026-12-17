using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>صلاحیت تدریس یک آموزش‌دهنده در یک درس (ورودی موتور: H4).</summary>
public class TeacherQualification : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StaffMemberId { get; set; }
    public StaffMember? StaffMember { get; set; }
    public Guid SubjectId { get; set; }
    public Subject? Subject { get; set; }
}

/// <summary>زنگ غیرقابل تدریس یک آموزش‌دهنده (ورودی موتور: H7 — محدودیت زمانی).</summary>
public class TeacherAvailability : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StaffMemberId { get; set; }
    public StaffMember? StaffMember { get; set; }
    /// <summary>روز هفته: 0=شنبه … 5=پنجشنبه.</summary>
    public int DayOfWeek { get; set; }
    /// <summary>ordinal زنگ (1..MaxPeriods).</summary>
    public int PeriodIndex { get; set; }
}

/// <summary>ترجیح نرم یک آموزش‌دهنده برای تدریس یک درس (ورودی موتور: S6).</summary>
public class TeacherPreference : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StaffMemberId { get; set; }
    public StaffMember? StaffMember { get; set; }
    public Guid SubjectId { get; set; }
    public Subject? Subject { get; set; }
    /// <summary>وزن ترجیح (≥۰؛ بالاتر = ترجیح بیشتر).</summary>
    public double Weight { get; set; } = 1.0;
}