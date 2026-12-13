using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>سال تحصیلی مدرسه؛ بازه شمسی/میلادی و وضعیت فعال.</summary>
public class AcademicYear : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }

    /// <summary>عنوان نمایشی، مثلاً «۱۴۰۴-۱۴۰۵».</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>سال شمسی شروع (مثلاً 1404).</summary>
    public int StartJalaliYear { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public bool IsCurrent { get; set; }
}