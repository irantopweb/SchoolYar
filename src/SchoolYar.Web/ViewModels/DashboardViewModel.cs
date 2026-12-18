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
    /// <summary>وضعیت حضور هفتگی (شنبه تا امروز). Value=null یعنی «ثبت نشده یا تعطیل» (نه صفر).</summary>
    public List<WeeklyAttendancePoint> WeeklyAttendance { get; set; } = [];
    /// <summary>عملکرد آموزشی پایه‌ها (میانگین درصد نمرات).</summary>
    public List<GradePerformance> GradePerformances { get; set; } = [];
    /// <summary>مبنای محاسبهٔ عملکرد آموزشی (پنجرهٔ سال تحصیلی و نوع میانگین) — برای شفاف‌سازی زیر نمودار.</summary>
    public string GradingBasis { get; set; } = string.Empty;
    public bool ShowGrading { get; set; }
    /// <summary>توزیع دانش‌آموزان در کلاس‌ها.</summary>
    public List<ChartSeriesPoint> StudentsByGrade { get; set; } = [];

    // ---------- سال نمایشی (سربرگ) ----------
    /// <summary>شناسهٔ سال تحصیلی انتخابی از سربرگ (null = سال جاری مدرسه).</summary>
    public Guid? DisplayYearId { get; set; }
    public string DisplayYearTitle { get; set; } = string.Empty;
    /// <summary>آیا سال نمایشی با سال جاری مدرسه متفاوت است؟</summary>
    public bool IsDisplayYearDifferent { get; set; }

    // ---------- برنامه امروز (تایم‌لاین) ----------
    /// <summary>رویدادهای امروز از همهٔ منابع (برنامه هفتگی، تقویم، کلاس مجازی، آزمون) — بدون تکرار.</summary>
    public List<TodayScheduleItem> TodaySchedule { get; set; } = [];

    // ---------- خلاصه مالی ----------
    /// <summary>جمع وصول‌شده، در انتظار دریافت (سررسید آینده) و معوق (سررسید گذشته) — بدون دوبارشماری.</summary>
    public FinanceSummaryModel FinanceSummary { get; set; } = new();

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

/// <summary>نقطهٔ نمودار حضور هفتگی؛ Value=null یعنی آن روز «ثبت نشده» یا « تعطیل » است (نه صفر).</summary>
public sealed class WeeklyAttendancePoint
{
    public string Label { get; set; } = string.Empty;
    public double? Value { get; set; }
    /// <summary>true اگر آن روز تعطیلی رسمی/مدرسه باشد.</summary>
    public bool IsHoliday { get; set; }
    /// <summary>توضیح شفاف (مثلاً « تعطیلی مدرسه » یا «حضور ثبت نشده»).</summary>
    public string Note { get; set; } = string.Empty;
}

/// <summary>یک آیتم تایم‌لاین «برنامه امروز» — منبع: برنامه هفتگی/تقویم/کلاس مجازی/آزمون.</summary>
public sealed class TodayScheduleItem
{
    public string Time { get; set; } = string.Empty;          // نمایش ساعت (مثلاً 08:00) — خالی یعنی بدون ساعت مشخص
    public string Title { get; set; } = string.Empty;
    public string TypeFa { get; set; } = string.Empty;        // نوع رویداد فارسی
    public string? ClassName { get; set; }
    public string? Meta { get; set; }                          // توضیح مختصر (وضعیت/کلاس)
    public string Url { get; set; } = "#";
    /// <summary>کلاس رنگی آیکن: teal/blue/purple/red/amber.</summary>
    public string Color { get; set; } = "teal";
    public int SortMinutes { get; set; }                       // مرتب‌سازی (دقیقه از نیمه‌شب)
}

/// <summary>خلاصهٔ مالی داشبورد. مخرج درصدها = مجموع اقساط (وصول‌شده + در انتظار + معوق) تا دوبارشماری نشود.</summary>
public sealed class FinanceSummaryModel
{
    /// <summary>مبالغ وصول‌شده (جمع پرداخت‌های ثبت‌شده).</summary>
    public decimal Collected { get; set; }
    /// <summary>اقساط در انتظار دریافت (سررسید آینده و پرداخت‌نشده).</summary>
    public decimal Pending { get; set; }
    /// <summary>اقساط معوق (سررسید گذشته و پرداخت‌نشده).</summary>
    public decimal Overdue { get; set; }
    /// <summary>مجموع مطالبات = در انتظار + معوق (مبنای کارت KPI).</summary>
    public decimal Receivable => Pending + Overdue;
    /// <summary>مخرج درصدها (برای شفاف‌سازی).</summary>
    public decimal Total => Collected + Pending + Overdue;
    public double CollectedPercent => Total > 0 ? (double)Math.Round(Collected * 100 / Total, 1) : 0;
    public double PendingPercent => Total > 0 ? (double)Math.Round(Pending * 100 / Total, 1) : 0;
    public double OverduePercent => Total > 0 ? (double)Math.Round(Overdue * 100 / Total, 1) : 0;
    /// <summary>مبنای محاسبه (نمایش زیر کارت).</summary>
    public string Basis { get; set; } = string.Empty;
}