using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>درس ارائه‌شده در مدرسه (قابل استفاده در برنامه هفتگی و ارزشیابی).</summary>
public class Subject : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    /// <summary>نام درس، مثلاً «ریاضی».</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>کد درس (اختیاری).</summary>
    public string? Code { get; set; }
    /// <summary>ساعت هفتگی مصوب (تعداد زنگ).</summary>
    public int WeeklyHours { get; set; } = 4;
    public bool IsActive { get; set; } = true;
}