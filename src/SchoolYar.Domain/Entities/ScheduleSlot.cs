using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>
/// یک زنگ از برنامه هفتگی یک کلاس: درس + آموزش‌دهنده در روز و ordinal زنگ مشخص.
/// یگانگی (کلاس، روز، زنگ) در لایه کنترل با <see cref="TimetableRules"/> اعمال می‌شود.
/// </summary>
public class ScheduleSlot : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid ClassroomId { get; set; }
    public Classroom Classroom { get; set; } = null!;
    public Guid SubjectId { get; set; }
    public Subject Subject { get; set; } = null!;
    /// <summary>آموزش‌دهنده مسئول تدریس (کارمند). اختیاری.</summary>
    public Guid? TeacherStaffId { get; set; }
    public StaffMember? TeacherStaff { get; set; }
    /// <summary>روز هفته: 0=شنبه ... 6=جمعه.</summary>
    public int DayOfWeek { get; set; }
    /// <summary>ordinal زنگ (1..MaxPeriods).</summary>
    public int PeriodIndex { get; set; }
    /// <summary>اتاق/راهرو (اختیاری).</summary>
    public string? Room { get; set; }
}