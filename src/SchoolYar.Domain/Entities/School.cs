using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

public enum SchoolType
{
    /// <summary>دولتی</summary>
    Public = 0,
    /// <summary>غیردولتی (هیئت امنایی/غیرانتفاعی)</summary>
    Private = 1,
}

/// <summary>مدرسه؛ واحد اصلی جداسازی اطلاعات (Tenant).</summary>
public class School : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? ShortName { get; set; }
    public SchoolType Type { get; set; }
    /// <summary>سطوح تحصیلی: Elementary / Secondary1 / Secondary2 / All</summary>
    public string EducationLevels { get; set; } = "All";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? LogoPath { get; set; }
    public string? PrincipalName { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>واحد پول نمایشی (مثلاً «ریال»).</summary>
    public string Currency { get; set; } = "ریال";
    /// <summary>منطقه زمانی تجاری مدرسه.</summary>
    public string TimeZoneId { get; set; } = "Asia/Tehran";
}