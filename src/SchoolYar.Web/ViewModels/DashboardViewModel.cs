namespace SchoolYar.Web.ViewModels;

public class DashboardViewModel
{
    public string SchoolName { get; set; } = string.Empty;
    public string ActiveRole { get; set; } = string.Empty;
    public int StudentCount { get; set; }
    public int ClassroomCount { get; set; }
    public int GuardianCount { get; set; }
    public int StaffCount { get; set; }
    public int PendingAdmissionCount { get; set; }
    public int UnreadMessageCount { get; set; }
    /// <summary>اقدامات موردنیاز کاربر (بند 11.03).</summary>
    public List<DashboardActionItem> MyActions { get; set; } = [];
    /// <summary>داده‌های نمودار: توزیع دانش‌آموزان بر اساس پایه.</summary>
    public List<ChartSeriesPoint> StudentsByGrade { get; set; } = [];
    /// <summary>روند ۷ روز اخیر درخواست‌های پذیرش.</summary>
    public List<ChartSeriesPoint> AdmissionsTrend { get; set; } = [];
}

public record DashboardActionItem(string Title, string Description, string Url, string Priority);

public record ChartSeriesPoint(string Label, double Value);