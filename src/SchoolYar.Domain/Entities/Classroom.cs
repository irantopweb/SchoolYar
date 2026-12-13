using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>کلاس/پایه تحصیلی در یک سال تحصیلی.</summary>
public class Classroom : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    /// <summary>نام کلاس، مثلاً «هفتم الف».</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>پایه تحصیلی (عدد پایه، ۱ تا ۱۲).</summary>
    public int GradeLevel { get; set; }
    public int Capacity { get; set; } = 30;
    /// <summary>کارشناس/آموزش‌دهنده مسئول کلاس (شناسه کاربر).</summary>
    public Guid? TeacherUserId { get; set; }
    public bool IsActive { get; set; } = true;
}