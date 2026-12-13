namespace SchoolYar.Domain.Common;

/// <summary>موجودیت وابسته به یک مدرسه (اجاره‌نشین/چندمستأجری).</summary>
public interface ISchoolScoped
{
    Guid SchoolId { get; set; }
}