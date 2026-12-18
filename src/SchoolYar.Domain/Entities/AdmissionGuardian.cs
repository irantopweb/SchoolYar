using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>
/// سرپرست/والد درخواست پذیرش (Phase 7.1.2 §3).
/// می‌تواند به رکورد Guardian موجود متصل باشد یا تا ثبت‌نام نهایی اطلاعات تماس مستقل نگه دارد.
/// </summary>
public class AdmissionGuardian : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public AdmissionRequest AdmissionRequest { get; set; } = null!;
    /// <summary>در صورت انتخاب سرپرست موجود، شناسهٔ همان سرپرست؛ در غیر این صورت null (اطلاعات مستقل).</summary>
    public Guid? GuardianId { get; set; }
    public Guardian? Guardian { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Mobile { get; set; } = string.Empty;
    public GuardianRelationship Relationship { get; set; } = GuardianRelationship.Father;
    /// <summary>سرپرست اصلی (اولویت تماس) — فیلدهای سرپرست اصلی روی خود درخواست هم نگهداری می‌شوند.</summary>
    public bool IsPrimary { get; set; }
    /// <summary>اولویت تماس (عدد کمتر = اولویت بالاتر).</summary>
    public int ContactPriority { get; set; } = 0;
    /// <summary>تماس اضطراری.</summary>
    public bool IsEmergency { get; set; }
    public string? Notes { get; set; }
}

/// <summary>نوع یادداشت کارشناس پذیرش (Phase 7.1.2 §7).</summary>
public enum AdmissionNoteType
{
    /// <summary>داخلی — هرگز به خانواده یا پرتال عمومی نمایش داده نمی‌شود.</summary>
    Internal = 0,
    /// <summary>تماس تلفنی</summary>
    PhoneCall = 1,
    /// <summary>مراجعه حضوری</summary>
    Visit = 2,
    /// <summary>پیگیری مدارک</summary>
    DocumentFollowUp = 3,
    /// <summary>توضیح قابل ارائه به خانواده</summary>
    FamilyExplanation = 4,
}

/// <summary>اولویت پیگیری یادداشت.</summary>
public enum AdmissionNotePriority
{
    Normal = 0,
    High = 1,
    Urgent = 2,
}

/// <summary>وضعیت پیگیری یادداشت.</summary>
public enum AdmissionFollowUpStatus
{
    /// <summary>بدون پیگیری</summary>
    None = 0,
    /// <summary>نیازمند پیگیری</summary>
    Planned = 1,
    /// <summary>پیگیری شد</summary>
    Completed = 2,
}

/// <summary>برچسب‌های فارسی یادداشت‌های پذیرش.</summary>
public static class AdmissionNoteRules
{
    public static string ToFa(AdmissionNoteType t) => t switch
    {
        AdmissionNoteType.Internal => "داخلی",
        AdmissionNoteType.PhoneCall => "تماس تلفنی",
        AdmissionNoteType.Visit => "مراجعه حضوری",
        AdmissionNoteType.DocumentFollowUp => "پیگیری مدارک",
        AdmissionNoteType.FamilyExplanation => "توضیح قابل ارائه به خانواده",
        _ => t.ToString(),
    };

    public static string ToFa(AdmissionNotePriority p) => p switch
    {
        AdmissionNotePriority.Normal => "عادی",
        AdmissionNotePriority.High => "با اولویت",
        AdmissionNotePriority.Urgent => "فوری",
        _ => p.ToString(),
    };

    public static string ToFa(AdmissionFollowUpStatus s) => s switch
    {
        AdmissionFollowUpStatus.None => "بدون پیگیری",
        AdmissionFollowUpStatus.Planned => "نیازمند پیگیری",
        AdmissionFollowUpStatus.Completed => "پیگیری شد",
        _ => s.ToString(),
    };
}

/// <summary>یادداشت کارشناس پذیرش روی درخواست (Phase 7.1.2 §7).</summary>
public class AdmissionNote : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public AdmissionRequest AdmissionRequest { get; set; } = null!;
    public string Text { get; set; } = string.Empty;
    public AdmissionNoteType NoteType { get; set; } = AdmissionNoteType.Internal;
    public AdmissionNotePriority Priority { get; set; } = AdmissionNotePriority.Normal;
    public AdmissionFollowUpStatus FollowUpStatus { get; set; } = AdmissionFollowUpStatus.None;
    /// <summary>تاریخ پیگیری بعدی (روز تقویمی).</summary>
    public DateTime? NextFollowUpDate { get; set; }
    public Guid? CreatedByUserId { get; set; }
}