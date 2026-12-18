namespace SchoolYar.Web.ViewModels;

/// <summary>
/// مرکز گزارش‌ها (/Reports) — انتخابگر واقعی دانش‌آموز/کلاس/سال با دادهٔ پایگاه داده.
/// جایگزین ViewData dynamic (که با List&lt;anonymous&gt; سازگار نبود و فهرست‌ها را خالی می‌کرد).
/// </summary>
public sealed class ReportsIndexViewModel
{
    public List<ReportStudentOption> Students { get; set; } = [];
    public List<ReportClassroomOption> Classrooms { get; set; } = [];
    public List<ReportYearOption> Years { get; set; } = [];

    /// <summary>پایه‌های یکتا موجود در کلاس‌های فعال (برای فیلتر زنجیره‌ای پایه→کلاس).</summary>
    public List<int> GradeLevels { get; set; } = [];

    public string? SelectedYearId { get; set; }
    public string? SelectedGrade { get; set; }
    public string? SelectedClassId { get; set; }
    public string? SearchTerm { get; set; }

    /// <summary>دلیل نمایش خالی بودن هر فهرست (پیام شفاف — هیچ Dropdown بدون توضیح خالی نمی‌ماند).</summary>
    public string StudentsEmptyReason { get; set; } = string.Empty;
    public string ClassroomsEmptyReason { get; set; } = string.Empty;
}

public sealed class ReportStudentOption
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public int GradeLevel { get; set; }
    public Guid? ClassroomId { get; set; }
    public string? ClassroomName { get; set; }
}

public sealed class ReportClassroomOption
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int GradeLevel { get; set; }
}

public sealed class ReportYearOption
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool IsCurrent { get; set; }
}