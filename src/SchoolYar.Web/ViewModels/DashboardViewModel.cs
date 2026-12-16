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
    /// <summary>وضعیت سه‌گانهٔ حضور امروز: ثبت‌نشده / ثبت‌ناقص / ثبت‌کامل.</summary>
    public TodayAttendanceState TodayAttendanceState { get; set; } = TodayAttendanceState.NotRecorded;
    /// <summary>توضیح وضعیت و مبنای محاسبهٔ حضور امروز (نمایش زیر KPI).</summary>
    public string TodayAttendanceDetail { get; set; } = string.Empty;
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
    /// <summary>مبنای محاسبهٔ عملکرد آموزشی (پنجرهٔ سال تحصیلی و نوع میانگین) — برای شفاف‌سازی زیر نمودار.</summary>
    public string GradingBasis { get; set; } = string.Empty;
    public bool ShowGrading { get; set; }
    /// <summary>توزیع دانش‌آموزان در کلاس‌ها.</summary>
    public List<ChartSeriesPoint> StudentsByGrade { get; set; } = [];

    // ---------- اقدامات در انتظار ----------
    public List<DashboardActionItem> MyActions { get; set; } = [];
    public int PendingApprovalExpenseCount { get; set; }
    public int DueInstallmentCount { get; set; }

    // ---------- هشدارهای هوشمند (قاعده‌محور؛ نه هوش مصنوعی) ----------
    public List<DashboardAlert> SmartAlerts { get; set; } = [];
}

/// <summary>وضعیت سه‌گانهٔ ثبت حضور امروز — تمایز «ثبت‌نشده» از «صفر غیبت».</summary>
public enum TodayAttendanceState
{
    /// <summary>هنوز هیچ رکورد حضوری برای امروز ثبت نشده است.</summary>
    NotRecorded,
    /// <summary>برخی دانش‌آموزان/کلاس‌ها ثبت شده‌اند ولی پوشش کامل نیست.</summary>
    Partial,
    /// <summary>حضور امروز کامل ثبت شده است.</summary>
    Complete,
}

public record DashboardActionItem(string Title, string Description, string Url, string Priority);

public record ChartSeriesPoint(string Label, double Value);

public record GradePerformance(string GradeName, double Percentage);

public record DashboardAlert(string Icon, string Text, string? Url, string Severity);