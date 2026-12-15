using SchoolYar.Domain.Entities;

namespace SchoolYar.Web.ViewModels;

/// <summary>ردیف فهرست انتخاب دانش‌آموز برای مشاهده کارنامه.</summary>
public class ReportCardIndexRow
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public string? ClassName { get; set; }
}

/// <summary>مدل کارنامه قابل چاپ یک دانش‌آموز.</summary>
public class ReportCardViewModel
{
    public Guid StudentId { get; set; }
    public Guid? YearId { get; set; }

    // سربرگ
    public string SchoolName { get; set; } = string.Empty;
    public string? PrincipalName { get; set; }
    public string YearTitle { get; set; } = string.Empty;

    // مشخصات دانش‌آموز
    public string StudentName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public string? ClassName { get; set; }
    public int GradeLevel { get; set; }

    // نتایج
    public List<SubjectReport> Subjects { get; set; } = [];
    public double Gpa { get; set; }
    public int Rank { get; set; }
    public int ClassSize { get; set; }
    public bool OverallPassed { get; set; }
}