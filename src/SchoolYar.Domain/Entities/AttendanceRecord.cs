using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>حالت‌های حضور دانش‌آموز در یک روز تحصیلی.</summary>
public enum AttendanceStatus
{
    /// <summary>حاضر (در زمان)</summary>
    Present = 0,
    /// <summary>حاضر با تأخیر</summary>
    Late = 1,
    /// <summary>غایب بدون توجیه</summary>
    Absent = 2,
    /// <summary>غایب با توجیه (مرخصی رسمی)</summary>
    Excused = 3,
    /// <summary>خروج زودهنگام — دانش‌آموز حاضر بوده اما پیش از پایان روز تحصیلی مدرسه را ترک کرده (OR-06 TASK 05).</summary>
    EarlyLeave = 4,
}

/// <summary>
/// رکورد حضور یک دانش‌آموز در یک روز مشخص.
/// مدل ثبت: **روزانه** — به‌ازای هر دانش‌آموز حداکثر یک رکورد در هر روز (ایندکس یکتای DB).
/// حضور به تفکیک زنگ/جلسه مدل‌سازی نشده و عمداً پشتیبانی نمی‌شود؛ اگر در آینده نیاز شد،
/// باید موجودیت جداگانه با کلید (دانش‌آموز، تاریخ، زنگ) ساخته شود تا این یگانگی حفظ بماند.
/// تاریخ به‌صورت «روز تقویمی» (Gregorian، بدون زمان) ذخیره می‌شود.
/// </summary>
public class AttendanceRecord : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    /// <summary>کلاس (denormalized برای گزارش‌گیری و فیلتر سریع).</summary>
    public Guid ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }

    /// <summary>تاریخ روز تحصیلی (فقط تاریخ؛ نیمه‌شب روز تقویمی مدرسه).</summary>
    public DateTime Date { get; set; }
    public AttendanceStatus Status { get; set; } = AttendanceStatus.Present;
    /// <summary>توضیح/توجیه غیبت یا تأخیر.</summary>
    public string? Note { get; set; }
    /// <summary>کاربر ثبت‌کننده (معلم/کارمند) و زمان ثبت.</summary>
    public Guid? RecordedByUserId { get; set; }
    public DateTime? RecordedAt { get; set; }

    // ===== OR-06 TASK 05: اصلاح با دلیل + تاریخچه =====
    /// <summary>کاربر اصلاح‌کنندهٔ بعدی (در صورت استفاده از جریان «اصلاح با دلیل»).</summary>
    public Guid? CorrectedByUserId { get; set; }
    /// <summary>دلیل اجباری هر اصلاح (در Audit هم ثبت می‌شود).</summary>
    public string? CorrectionReasonFa { get; set; }
    /// <summary>زمان آخرین اصلاح (UTC).</summary>
    public DateTime? CorrectedAtUtc { get; set; }
}

/// <summary>
/// قواعد خالص و قابل تست حضور و غیاب (بدون وابستگی به EF یا HTTP).
/// الگو مشابه <see cref="AdmissionWorkflow"/>: منطق کسب‌وکار در دامنه، isolated و testable.
/// </summary>
public static class AttendanceRules
{
    /// <summary>آیا این حالت «حضور» محسوب می‌شود؟ (حاضر یا تأخیر یا خروج زودهنگام — خروج زودهنگام حضور جزئی است و مثل غیبت جریمه نمی‌شود).</summary>
    public static bool IsPresent(AttendanceStatus status) =>
        status is AttendanceStatus.Present or AttendanceStatus.Late or AttendanceStatus.EarlyLeave;

    /// <summary>غیبت بدون توجیه (محرک اعلان/پیگیری).</summary>
    public static bool IsUnexcusedAbsent(AttendanceStatus status) =>
        status == AttendanceStatus.Absent;

    /// <summary>
    /// نرخ حضور درصدی: (حاضر+تأخیر) ÷ کل رکوردها × ۱۰۰، با گرد کردن به یک رقم اعشار.
    /// مخرج = تمام رکوردهای ثبت‌شده آن بازه (مرخصی هم شمرده می‌شود).
    /// </summary>
    public static double ComputeAttendanceRate(IEnumerable<AttendanceStatus> statuses)
    {
        var list = statuses as IReadOnlyList<AttendanceStatus> ?? statuses.ToList();
        if (list.Count == 0) return 0;
        var present = list.Count(IsPresent);
        return Math.Round(present * 100.0 / list.Count, 1);
    }

    /// <summary>نام فارسی حالت.</summary>
    public static string ToFa(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => "حاضر",
        AttendanceStatus.Late => "تأخیر",
        AttendanceStatus.Absent => "غایب",
        AttendanceStatus.Excused => "مرخصی",
        AttendanceStatus.EarlyLeave => "خروج زودهنگام",
        _ => status.ToString(),
    };

    /// <summary>کلاس CSS badge برای هر حالت (سازگار با Design System).</summary>
    public static string BadgeClass(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => "status-active",
        AttendanceStatus.Late => "status-info",
        AttendanceStatus.Absent => "status-danger",
        AttendanceStatus.Excused => "status-pending",
        AttendanceStatus.EarlyLeave => "status-warning",
        _ => "status-info",
    };

    /// <summary>آیکون Bootstrap Icons متناظر هر حالت.</summary>
    public static string Icon(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => "bi-check-circle",
        AttendanceStatus.Late => "bi-clock-history",
        AttendanceStatus.Absent => "bi-x-circle",
        AttendanceStatus.Excused => "bi-envelope-paper",
        AttendanceStatus.EarlyLeave => "bi-box-arrow-right",
        _ => "bi-question-circle",
    };
}