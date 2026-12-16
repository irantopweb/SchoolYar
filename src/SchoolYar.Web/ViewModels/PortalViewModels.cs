namespace SchoolYar.Web.ViewModels;

/// <summary>فرزندِ متصل به والد (نمای فهرست پنل والدین).</summary>
public class ParentChildRow
{
    public Guid StudentId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public string? ClassName { get; set; }
    public string RelationshipFa { get; set; } = string.Empty;
}

public class ParentGradeRow
{
    public string Subject { get; set; } = string.Empty;
    public string ExamTitle { get; set; } = string.Empty;
    public decimal Score { get; set; }
    public decimal MaxScore { get; set; }
}

public class ParentScheduleRow
{
    public int Day { get; set; }
    public int Period { get; set; }
    public string Subject { get; set; } = string.Empty;
}

/// <summary>جزئیات یک فرزند در پنل والدین (تجمیع از نمرات/حضور/مالی/برنامه).</summary>
public class ParentChildDetailViewModel
{
    public Guid StudentId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public string? ClassName { get; set; }
    public decimal AverageScore { get; set; }
    public int PresentCount { get; set; }
    public int AbsentCount { get; set; }
    public int LateCount { get; set; }
    public int UnpaidInstallments { get; set; }
    public List<ParentGradeRow> Grades { get; set; } = [];
    public List<ParentScheduleRow> Schedule { get; set; } = [];
}

/// <summary>سطر رستری کلاس (دانش‌آموز + معدل تقریبی).</summary>
public class RosterRow
{
    public Guid StudentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public decimal Average { get; set; }
}