namespace SchoolYar.Web.ViewModels;

/// <summary>
/// مدل داشبورد فرماندهی مدرسه: شاخص‌های روزانه، نمودارها، اقدامات در انتظار و هشدارهای هوشمند.
/// </summary>
public class DashboardViewModel
{
    public string SchoolName { get; set; } = string.Empty;
    public string ActiveRole { get; set; } = string.Empty;
    public string TodayJalali { get; set; } = string.Empty;

    // ---------- ردیف شاخص‌های کلیدی (KPI) ----------
    public int StudentCount { get; set; }
    /// <summary>نرخ حضور امروز (٪) — null یعنی هنوز حضور امروز ثبت نشده.</summary>
    public double? TodayAttendanceRate { get; set; }
    /// <summary>تعداد غیبت بدون توجیه امروز.</summary>
    public int TodayAbsentCount { get; set; }
    /// <summary>مطالبات مالی (مانده صورت‌حساب‌های فعال) — فقط با مجوز مالی.</summary>
    public decimal FinancialReceivable { get; set; }
    public bool ShowFinance { get; set; }

    // ---------- شمارش‌های پایه ----------
    public int ClassroomCount { get; set; }
    public int GuardianCount { get; set; }
    public int StaffCount { get; set; }
    public int UnreadMessageCount { get; set; }
    public int PendingAdmissionCount { get; set; }

    // ---------- نمودارها ----------
    /// <summary>وضعیت حضور هفتگی (شنبه تا امروز) به‌صورت درصد.</summary>
    public List<ChartSeriesPoint> WeeklyAttendance { get; set; } = [];
    /// <summary>عملکرد آموزشی پایه‌ها (میانگین درصد نمرات).</summary>
    public List<GradePerformance> GradePerformances { get; set; } = [];
    public bool ShowGrading { get; set; }
    /// <summary>توزیع دانش‌آموزان در کلاس‌ها.</summary>
    public List<ChartSeriesPoint> StudentsByGrade { get; set; } = [];

    // ---------- اقدامات در انتظار ----------
    public List<DashboardActionItem> MyActions { get; set; } = [];
    public int PendingApprovalExpenseCount { get; set; }
    public int DueInstallmentCount { get; set; }

    // ---------- دستیار هوشمند مدیر ----------
    public List<DashboardAlert> SmartAlerts { get; set; } = [];
}

public record DashboardActionItem(string Title, string Description, string Url, string Priority);

public record ChartSeriesPoint(string Label, double Value);

public record GradePerformance(string GradeName, double Percentage);

public record DashboardAlert(string Icon, string Text, string? Url, string Severity);