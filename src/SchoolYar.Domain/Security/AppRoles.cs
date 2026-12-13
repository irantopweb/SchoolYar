namespace SchoolYar.Domain.Security;

/// <summary>نقش‌های سامانه؛ نقش‌های فنی از نقش‌های کسب‌وکاری جدا هستند (بند 05.08).</summary>
public static class AppRoles
{
    /// <summary>مدیرکل پلتفرم (نگهداری‌کننده مدارس) — خارج از scop مدرسه.</summary>
    public const string PlatformAdmin = "PlatformAdmin";
    /// <summary>مدیر مدرسه / مدیر سامانه مدرسه.</summary>
    public const string SchoolAdmin = "SchoolAdmin";
    public const string Principal = "Principal";
    public const string DeputyEducation = "DeputyEducation";
    public const string DeputyDisciplinary = "DeputyDisciplinary";
    public const string Teacher = "Teacher";
    public const string Counselor = "Counselor";
    public const string FinancialOfficer = "FinancialOfficer";
    public const string ExecutiveStaff = "ExecutiveStaff";
    public const string Parent = "Parent";
    public const string Student = "StudentRole";

    public static readonly string[] All =
    [
        PlatformAdmin, SchoolAdmin, Principal, DeputyEducation, DeputyDisciplinary,
        Teacher, Counselor, FinancialOfficer, ExecutiveStaff, Parent, Student,
    ];

    public static string ToFa(string role) => role switch
    {
        PlatformAdmin => "مدیرکل پلتفرم",
        SchoolAdmin => "مدیر مدرسه",
        Principal => "مدیر",
        DeputyEducation => "معاون آموزشی",
        DeputyDisciplinary => "معاون انضباطی",
        Teacher => "آموزش‌دهنده",
        Counselor => "مشاور",
        FinancialOfficer => "مسئول مالی",
        ExecutiveStaff => "کارمند اجرایی",
        Parent => "والد/سرپرست",
        Student => "دانش‌آموز",
        _ => role,
    };
}