using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

// ===================== Phase 3.2: پرتال‌های حرفه‌ای نقش‌محور =====================

/// <summary>وضعیت‌های گردش کار درخواست جلسهٔ والد–معلم (§6 Phase 3.2).</summary>
public enum ParentMeetingStatus
{
    Requested = 0,
    UnderReview = 1,
    Accepted = 2,
    Rescheduled = 3,
    Rejected = 4,
    Completed = 5,
    Cancelled = 6,
    /// <summary>OR-07.1 TASK 03: زمان پیشنهادی (توسط معلم/مدیر) ثبت شد — در انتظار تأیید والد.</summary>
    TimeProposed = 7,
}

/// <summary>OR-07.1 TASK 03: نوع برگزاری جلسه (حضوری/آنلاین).</summary>
public enum ParentMeetingMode
{
    InPerson = 0,
    Online = 1,
}

/// <summary>OR-07.1 TASK 03: ثبت حضور در جلسه.</summary>
public enum ParentMeetingAttendance
{
    NotRecorded = 0,
    Present = 1,
    Absent = 2,
}

/// <summary>درخواست جلسهٔ والد با معلم — با گردش کار کامل و زمان‌های پیشنهادی.</summary>
public class ParentMeetingRequest : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    public Guid GuardianId { get; set; }
    public Guardian? Guardian { get; set; }
    public Guid? TeacherStaffId { get; set; }
    public StaffMember? TeacherStaff { get; set; }
    public Guid? SubjectId { get; set; }
    public Subject? Subject { get; set; }
    public ParentMeetingStatus Status { get; set; } = ParentMeetingStatus.Requested;
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>زمان‌های پیشنهادی والد (CSV رشتهٔ شمسی «yyyy/MM/dd HH:mm»).</summary>
    public string? ProposedSlotsFaCsv { get; set; }
    public string? ParentNote { get; set; }

    /// <summary>زمان‌های پیشنهادی معلم (CSV) — معلم می‌تواند زمان پیشنهادی بدهد.</summary>
    public string? TeacherProposedSlotsFaCsv { get; set; }

    /// <summary>زمان نهایی تأییدشدهٔ جلسه (UTC) — در صورت پذیرش.</summary>
    public DateTime? ScheduledStartUtc { get; set; }
    public DateTime? ScheduledEndUtc { get; set; }

    public string? ResponseNote { get; set; }
    public Guid? RespondedByUserId { get; set; }
    public DateTime? RespondedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }

    // ===================== OR-07.1 TASK 03: موارد افزودهٔ گردش کار کامل (additive) =====================
    /// <summary>نوع برگزاری جلسه (حضوری/آنلاین).</summary>
    public ParentMeetingMode Mode { get; set; } = ParentMeetingMode.InPerson;
    /// <summary>علت/موضوع درخواست جلسه (خلاصه‌ای که والد/معلم/مدیر عنوان می‌کند).</summary>
    public string? ReasonFa { get; set; }
    /// <summary>درخواست از سوی معلم/مدیر؟ (false = والد).</summary>
    public bool RequestedByStaff { get; set; }
    public Guid? RequestedByUserId { get; set; }
    /// <summary>یادداشت داخلی مدرسه (محرمانه — هرگز برای والد/دانش‌آموز نمایش داده نمی‌شود).</summary>
    public string? InternalNoteFa { get; set; }
    /// <summary>خلاصهٔ قابل انتشار برای خانواده (والد/دانش‌آموز در صورت مجاز).</summary>
    public string? SharedSummaryFa { get; set; }
    /// <summary>نتیجه/صورتجلسه قابل انتشار برای خانواده.</summary>
    public string? OutcomeFa { get; set; }
    /// <summary>اقدام پیگیری مورد انتظار از مدرسه/خانواده.</summary>
    public string? FollowUpActionsFa { get; set; }
    /// <summary>مسئول انجام اقدام پیگیری (StaffMember.Id).</summary>
    public Guid? FollowUpOwnerStaffId { get; set; }
    public StaffMember? FollowUpOwnerStaff { get; set; }
    /// <summary>مهلت پیگیری (UTC).</summary>
    public DateTime? FollowUpDueUtc { get; set; }
    /// <summary>حضور ثبت‌شده برای جلسه.</summary>
    public ParentMeetingAttendance Attendance { get; set; } = ParentMeetingAttendance.NotRecorded;
    /// <summary>دلیل لغو (در صورت لغو توسط والد/معلم/مدیر).</summary>
    public string? CancellationReasonFa { get; set; }

    // ===================== OR-07.2.1 TASK 01: زمان واقعی برگزاری و حاضران =====================
    /// <summary>زمان واقعی شروع برگزاری جلسه (UTC).</summary>
    public DateTime? ActualStartUtc { get; set; }
    /// <summary>زمان واقعی پایان برگزاری جلسه (UTC).</summary>
    public DateTime? ActualEndUtc { get; set; }
    /// <summary>حضور معلم در جلسه (ثبت‌شده در فرم خاتمه).</summary>
    public ParentMeetingAttendance TeacherAttendance { get; set; } = ParentMeetingAttendance.NotRecorded;
    /// <summary>حضور والد/سرپرست در جلسه.</summary>
    public ParentMeetingAttendance ParentAttendance { get; set; } = ParentMeetingAttendance.NotRecorded;
    /// <summary>حضور دانش‌آموز در جلسه (اختیاری).</summary>
    public ParentMeetingAttendance StudentAttendance { get; set; } = ParentMeetingAttendance.NotRecorded;
    /// <summary>عنوان جلسه/موضوع (برای صورت‌جلسه) — در کنار ReasonFa.</summary>
    public string? TitleFa { get; set; }

    // ===================== OR-07.2.1 TASK 03: صورت‌جلسه ساخت‌یافته =====================
    /// <summary>موضوعات مطرح‌شده در جلسه (صورت‌جلسه).</summary>
    public string? MinutesTopicsFa { get; set; }
    /// <summary>مصوبات/تصمیمات اتخاذشده.</summary>
    public string? MinutesDecisionsFa { get; set; }
    /// <summary>پیشنهادهای معلم.</summary>
    public string? MinutesSuggestionsFa { get; set; }
    /// <summary>توافقات والدین و مدرسه.</summary>
    public string? MinutesAgreementsFa { get; set; }
    /// <summary>مسائل شناسایی‌شده.</summary>
    public string? MinutesIssuesFa { get; set; }
    /// <summary>کاربر ثبت‌کنندهٔ صورت‌جلسه.</summary>
    public Guid? MinutesRecordedByUserId { get; set; }
    /// <summary>زمان ثبت صورت‌جلسه (UTC).</summary>
    public DateTime? MinutesRecordedAtUtc { get; set; }
    /// <summary>تعداد اصلاحات صورت‌جلسه (تاریخچه).</summary>
    public int MinutesRevisionCount { get; set; }
    /// <summary>آخرین دلیل اصلاح صورت‌جلسه.</summary>
    public string? MinutesLastRevisionReasonFa { get; set; }

    /// <summary>
    /// OR-07.2.1 / OR-07.2.2 TASK 03: آیا جلسه «ناقص» است؟ — خاتمه‌یافته اما بدون اطلاعات ضروری صورت‌جلسه/حضور
    /// (رکوردهای قدیمی ناسازگار؛ بدون تغییر خودکار). سیاست واحد از <see cref="ParentMeetingCompletenessRules"/>.
    /// </summary>
    public bool IsIncomplete => ParentMeetingCompletenessRules.IsMinutesIncomplete(this);

    public static string ToFa(ParentMeetingStatus s) => s switch
    {
        ParentMeetingStatus.Requested => "درخواست شده",
        ParentMeetingStatus.UnderReview => "در حال بررسی",
        ParentMeetingStatus.Accepted => "تأیید شده",
        ParentMeetingStatus.Rescheduled => "زمان‌یابی مجدد",
        ParentMeetingStatus.Rejected => "رد شده",
        ParentMeetingStatus.Completed => "برگزار شده",
        ParentMeetingStatus.Cancelled => "لغو شده",
        ParentMeetingStatus.TimeProposed => "زمان پیشنهادی — در انتظار تأیید والد",
        _ => s.ToString(),
    };

    public static string BadgeClass(ParentMeetingStatus s) => s switch
    {
        ParentMeetingStatus.Accepted => "status-active",
        ParentMeetingStatus.Completed => "status-info",
        ParentMeetingStatus.Rejected or ParentMeetingStatus.Cancelled => "status-danger",
        ParentMeetingStatus.TimeProposed => "status-warning",
        _ => "status-pending",
    };

    public static string ModeFa(ParentMeetingMode m) => m switch
    {
        ParentMeetingMode.Online => "آنلاین",
        _ => "حضوری",
    };

    public static string AttendanceFa(ParentMeetingAttendance a) => a switch
    {
        ParentMeetingAttendance.Present => "حاضر",
        ParentMeetingAttendance.Absent => "غایب",
        _ => "ثبت نشده",
    };
}

/// <summary>
/// OR-07.1 TASK 03: ماشین حالت خالص گردش کار جلسهٔ اولیا–معلم (قابل تست، بدون EF/HTTP).
/// گذارهای مجاز وضعیت و وضعیت‌های باز/پایانی/گام بعدی.
/// </summary>
public static class ParentMeetingWorkflow
{
    public static bool CanTransition(ParentMeetingStatus from, ParentMeetingStatus to) => (from, to) switch
    {
        (ParentMeetingStatus.Requested, ParentMeetingStatus.UnderReview) => true,
        (ParentMeetingStatus.Requested, ParentMeetingStatus.Accepted) => true,
        (ParentMeetingStatus.Requested, ParentMeetingStatus.TimeProposed) => true,
        (ParentMeetingStatus.Requested, ParentMeetingStatus.Rescheduled) => true,
        (ParentMeetingStatus.Requested, ParentMeetingStatus.Rejected) => true,
        (ParentMeetingStatus.Requested, ParentMeetingStatus.Cancelled) => true,

        (ParentMeetingStatus.UnderReview, ParentMeetingStatus.Accepted) => true,
        (ParentMeetingStatus.UnderReview, ParentMeetingStatus.TimeProposed) => true,
        (ParentMeetingStatus.UnderReview, ParentMeetingStatus.Rescheduled) => true,
        (ParentMeetingStatus.UnderReview, ParentMeetingStatus.Rejected) => true,
        (ParentMeetingStatus.UnderReview, ParentMeetingStatus.Cancelled) => true,

        (ParentMeetingStatus.TimeProposed, ParentMeetingStatus.Accepted) => true,     // تأیید زمان توسط والد
        (ParentMeetingStatus.TimeProposed, ParentMeetingStatus.TimeProposed) => true, // پیشنهاد زمان دیگر
        (ParentMeetingStatus.TimeProposed, ParentMeetingStatus.Cancelled) => true,
        (ParentMeetingStatus.TimeProposed, ParentMeetingStatus.Rejected) => true,

        (ParentMeetingStatus.Rescheduled, ParentMeetingStatus.Accepted) => true,
        (ParentMeetingStatus.Rescheduled, ParentMeetingStatus.TimeProposed) => true,
        (ParentMeetingStatus.Rescheduled, ParentMeetingStatus.Cancelled) => true,
        (ParentMeetingStatus.Rescheduled, ParentMeetingStatus.Rejected) => true,

        (ParentMeetingStatus.Accepted, ParentMeetingStatus.Completed) => true,
        (ParentMeetingStatus.Accepted, ParentMeetingStatus.Cancelled) => true,
        (ParentMeetingStatus.Accepted, ParentMeetingStatus.TimeProposed) => true,   // تغییر زمان → تأیید مجدد والد
        (ParentMeetingStatus.Accepted, ParentMeetingStatus.Accepted) => true,      // تغییر ساعت (همان تأیید)

        (ParentMeetingStatus.Completed, ParentMeetingStatus.Accepted) => true,      // اصلاح/بازگشایی نتیجه (با دلیل)
        _ => false,
    };

    /// <summary>وضعیت پایانی؟ (Completed/Rejected/Cancelled)</summary>
    public static bool IsTerminal(ParentMeetingStatus s) => s is ParentMeetingStatus.Completed
        or ParentMeetingStatus.Rejected or ParentMeetingStatus.Cancelled;

    /// <summary>وضعیت باز/فعال؟ (نیازمند اقدام مدرسه یا والد)</summary>
    public static bool IsOpen(ParentMeetingStatus s) => s is ParentMeetingStatus.Requested
        or ParentMeetingStatus.UnderReview or ParentMeetingStatus.TimeProposed
        or ParentMeetingStatus.Rescheduled or ParentMeetingStatus.Accepted;

    /// <summary>گام بعدی پیشنهادی فارسی برای نمایش به کاربر (متن راهنما).</summary>
    public static string NextStepFa(ParentMeetingStatus s) => s switch
    {
        ParentMeetingStatus.Requested => "در انتظار بررسی معلم/مدرسه — می‌توانید زمان پیشنهاد دهید، بپذیرید یا رد کنید.",
        ParentMeetingStatus.UnderReview => "مدرسه در حال بررسی درخواست است.",
        ParentMeetingStatus.TimeProposed => "زمان پیشنهادی ثبت شد — والد باید زمان را تأیید یا زمان جدید پیشنهاد کند.",
        ParentMeetingStatus.Rescheduled => "در انتظار تأیید والد برای زمان جدید.",
        ParentMeetingStatus.Accepted => "زمان تأییدشد — جلسه در تقویم طرفین ثبت شد؛ پس از برگزاری، نتیجه و اقدامات پیگیری ثبت شود.",
        ParentMeetingStatus.Completed => "جلسه برگزار شد — نتیجه و پیگیری‌ها ثبت شد.",
        ParentMeetingStatus.Rejected => "درخواست رد شد (پایان).",
        ParentMeetingStatus.Cancelled => "جلسه لغو شد (پایان).",
        _ => "",
    };

    /// <summary>
    /// OR-07.2.3 TASK 03: «گام بعدی» مبتنی بر دادهٔ واقعی جلسه و اقدامات پیگیری آن (به‌جای پیام ثابت وضعیت‌محور).
    /// نمونه‌های مهم: صورت‌جلسهٔ ناقص، اطلاعات حضور ناقص، جلسهٔ موعدگذشته بدون برگزاری، بدون اقدام پیگیری،
    /// اقدامات باز، در انتظار تأیید مصوبات، تکمیل تمام اقدامات.
    /// </summary>
    public static string NextStepFa(ParentMeetingRequest m, DateTime nowUtc,
        IEnumerable<MeetingFollowUpAction>? actions = null)
    {
        if (m.Status == ParentMeetingStatus.Cancelled) return "جلسه لغو شد (پایان).";
        if (m.Status == ParentMeetingStatus.Rejected) return "درخواست رد شد (پایان).";

        if (m.Status == ParentMeetingStatus.Completed)
        {
            var list = actions?.Where(a => a.MeetingId == m.Id && !a.IsDeleted).ToList();
            var incomplete = ParentMeetingCompletenessRules.IsMinutesIncomplete(m);
            var missing = new List<string>();
            if (!ParentMeetingCompletenessRules.HasMinutesContent(m)) missing.Add("صورت‌جلسه");
            if (!ParentMeetingCompletenessRules.HasActualTiming(m)) missing.Add("زمان واقعی برگزاری");
            if (!ParentMeetingCompletenessRules.HasIndividualAttendance(m)) missing.Add("حضور فردی شرکت‌کنندگان");
            if (!ParentMeetingCompletenessRules.HasAttendance(m)) missing.Add("حضور کلی جلسه");
            if (incomplete)
                return "جلسه برگزار شده اما اطلاعات ناقص است (" + string.Join("، ", missing) +
                       ") — تکمیل صورت‌جلسه و حضور لازم است.";
            if (list is null || list.Count == 0)
                return "صورت‌جلسه ثبت شده است — هنوز اقدام پیگیری‌ای برای این جلسه تعریف نشده است.";
            var pending = list.Count(a => a.Status == FollowUpActionStatus.SubmittedForApproval);
            var open = list.Count(a => !FollowUpWorkflow.IsFinal(a.Status));
            if (pending > 0)
                return $"مصوبات ثبت شده — {pending} اقدام در انتظار تأیید مدیر است.";
            if (open > 0)
                return $"صورت‌جلسه کامل است — {open} اقدام پیگیری باز است (در انتظار انجام/تأیید).";
            return "همهٔ اقدامات پیگیری تأیید نهایی شده‌اند — جلسه و مصوبات تکمیل‌شده است.";
        }

        if (m.Status == ParentMeetingStatus.Accepted)
        {
            if (!ParentMeetingTimingRules.HasElapsed(m, nowUtc))
                return "زمان تأییدشده — جلسه در تقویم طرفین ثبت شده و هنوز برگزار نشده است.";
            if (ParentMeetingCompletenessRules.IsNoShow(m, nowUtc))
                return "زمان جلسه گذشته و عدم حضور ثبت شده است — جلسه برگزار نشد.";
            return "موعد جلسه گذشته اما وضعیت برگزاری مشخص نشده — ثبت برگزاری (صورت‌جلسه و حضور) یا ثبت عدم حضور لازم است.";
        }

        if (m.Status is ParentMeetingStatus.TimeProposed or ParentMeetingStatus.Rescheduled)
            return "در انتظار تأیید زمان توسط طرف مقابل (والد/معلم).";

        if (m.Status == ParentMeetingStatus.UnderReview)
            return "مدرسه در حال بررسی درخواست است.";
        if (m.Status == ParentMeetingStatus.Requested)
            return "در انتظار بررسی معلم/مدرسه — می‌توانید زمان پیشنهاد دهید، بپذیرید یا رد کنید.";

        return "";
    }
}

/// <summary>
/// OR-07.2.1 TASK 01: قواعد خالص زمان‌بندی/خاتمهٔ جلسه (قابل تست، بدون EF/HTTP).
/// ریشهٔ ایراد بحرانی: «انجام شد» جلسهٔ آینده باید سمت سرور رد شود.
/// </summary>
public static class ParentMeetingTimingRules
{
    /// <summary>آیا موعد جلسه (ScheduledStartUtc) گذشته است؟ بدون زمان → false (نمی‌توان خاتمه داد).</summary>
    public static bool HasElapsed(ParentMeetingRequest m, DateTime nowUtc) =>
        m.ScheduledStartUtc is DateTime s && nowUtc >= s;

    /// <summary>آیا جلسه «آینده» است؟ (زمان دارد و هنوز نرسیده)</summary>
    public static bool IsFuture(ParentMeetingRequest m, DateTime nowUtc) =>
        m.ScheduledStartUtc is DateTime s && nowUtc < s;

    /// <summary>
    /// آیا می‌توان جلسه را «برگزارشده/خاتمه‌یافته» کرد؟
    /// شرط: گذار وضعیت مجاز (Accepted→Completed) و زمان جلسه گذشته باشد (خاتمهٔ جلسهٔ آینده رد می‌شود).
    /// </summary>
    public static bool CanMarkCompleted(ParentMeetingRequest m, DateTime nowUtc) =>
        ParentMeetingWorkflow.CanTransition(m.Status, ParentMeetingStatus.Completed) && HasElapsed(m, nowUtc);

    /// <summary>
    /// آیا جلسه در وضعیت «قابل برگزاری» است ولی هنوز زمانش نرسیده؟ (برای پیام صریح فارسی)
    /// </summary>
    public static bool IsAwaitingScheduledTime(ParentMeetingRequest m, DateTime nowUtc) =>
        m.Status == ParentMeetingStatus.Accepted && m.ScheduledStartUtc is DateTime s && nowUtc < s;

    /// <summary>پیام فارسی صریح برای رد خاتمهٔ جلسه آینده یا بدون زمان.</summary>
    public static string CompletionBlockReasonFa(ParentMeetingRequest m, DateTime nowUtc)
    {
        if (m.Status != ParentMeetingStatus.Accepted && !ParentMeetingWorkflow.CanTransition(m.Status, ParentMeetingStatus.Completed))
            return $"این جلسه در وضعیت «{ParentMeetingRequest.ToFa(m.Status)}» است و خاتمهٔ آن مجاز نیست.";
        if (m.ScheduledStartUtc is null)
            return "این جلسه زمان تأییدشده‌ای ندارد؛ ابتدا زمان جلسه را تأیید کنید سپس پس از برگزاری، نتیجه را ثبت کنید.";
        if (m.ScheduledStartUtc is DateTime s && nowUtc < s)
            return $"جلسه برای {SchoolYar.Domain.Services.PersianDateHelper.ToJalaliDateTimeString(s)} زمان‌بندی شده و هنوز برگزار نشده است؛ خاتمهٔ جلسهٔ آینده مجاز نیست.";
        return "";
    }

    // ===================== OR-07.2.3 TASK 01: اعتبارسنجی زمان جلسات (گذشته مجاز نیست) =====================

    /// <summary>آیا این زمان (UTC) در گذشته است؟ (زمان‌های دقیقاً برابر «حال» مجاز تلقی می‌شوند)</summary>
    public static bool IsSlotPast(DateTime slotUtc, DateTime nowUtc) => slotUtc < nowUtc;

    /// <summary>
    /// اعتبارسنجی «زمان‌های پیشنهادی» برای درخواست عادی جلسه یا پیشنهاد زمان جایگزین:
    /// - اگر CSV خالی باشد → NULL (اختیاری).
    /// - خط‌های نامعتبر نادیده گرفته می‌شوند (تشخیص غلط ممنوع)؛ اگر هیچ زمان معتبری نباشد → خطای «نامعتبر».
    /// - اگر «همهٔ» زمان‌های معتبر در گذشته باشند → خطای «زمان گذشته مجاز نیست».
    /// خروجی: پیام خطا (null = مجاز).
    /// </summary>
    public static string? ValidateProposedSlotsFa(string? slotsFaCsv, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(slotsFaCsv)) return null; // اختیاری در فرم
        var slots = SchoolYar.Domain.Services.PersianDateHelper.ParseSlotsCsvToUtc(slotsFaCsv);
        if (slots.Count == 0)
            return "زمان‌های پیشنهادی معتبر نیستند؛ لطفاً تاریخ شمسی معتبر مانند 1405/10/12 14:30 وارد کنید.";
        if (slots.All(s => IsSlotPast(s, nowUtc)))
            return "زمان پیشنهادی در گذشته است؛ برای درخواست عادی جلسه، زمان باید در آینده باشد.";
        return null;
    }

    /// <summary>
    /// اعتبارسنجی «زمان انتخاب‌شده برای پذیرش/تأیید جلسه» (مثلاً معلم زمان می‌پذیرد یا والد تأیید می‌کند):
    /// زمان باید در آینده باشد. خروجی: پیام خطا (null = مجاز).
    /// </summary>
    public static string? ValidateAcceptableSlotFa(DateTime slotUtc, DateTime nowUtc)
    {
        if (IsSlotPast(slotUtc, nowUtc))
            return $"زمان انتخاب‌شده ({SchoolYar.Domain.Services.PersianDateHelper.ToJalaliDateTimeString(slotUtc)}) در گذشته است و نمی‌توان جلسهٔ جدید را برای آن زمان پذیرفت/تأیید کرد.";
        return null;
    }
}

/// <summary>
/// OR-07.2.2 TASK 03: سیاست واحد «کامل بودن جلسه/صورت‌جلسه» (قابل تست، بدون EF/HTTP).
/// یک منبع واحد برای تشخیص «ناقص» در Domain، میز مدیر، صفحات جلسه و نمای والد — به‌جای چند قاعدهٔ پراکنده.
/// </summary>
public enum ParentMeetingCompleteness
{
    /// <summary>جلسه زمان‌بندی شده و موعدش نرسیده (Accepted و آینده)</summary>
    Scheduled = 0,
    /// <summary>برگزارشده اما صورت‌جلسه/حضور/زمان واقعی معتبر ندارد (رکورد ناقص)</summary>
    HeldIncomplete = 1,
    /// <summary>جلسه برگزارشده و صورت‌جلسه کامل است (نتیجه/موضوعات، حضور، زمان واقعی)</summary>
    HeldComplete = 2,
    /// <summary>لغوشده یا ردشده</summary>
    Cancelled = 3,
    /// <summary>در حال گردش (درخواست/بررسی/پیشنهاد زمان)</summary>
    InProgress = 4,
    /// <summary>OR-07.2.3: «در انتظار تأیید طرفین» — زمان پیشنهاد شده و منتظر تأیید والد/معلم</summary>
    AwaitingConfirmation = 5,
    /// <summary>OR-07.2.3: «موعد گذشته؛ وضعیت برگزاری مشخص نشده» — زمان جلسه گذشته اما برگزاری ثبت نشده</summary>
    PastNoOutcome = 6,
    /// <summary>OR-07.2.3: «برگزار نشده / عدم حضور»</summary>
    NotHeld = 7,
    /// <summary>OR-07.2.3: «صورت‌جلسه تکمیل‌شده — دارای مصوبات باز»</summary>
    OpenActions = 8,
    /// <summary>OR-07.2.3: «مصوبات تکمیل‌شده (همهٔ اقدامات تأیید نهایی)»</summary>
    ActionsCompleted = 9,
}

public static class ParentMeetingCompletenessRules
{
    public static bool HasMinutesContent(ParentMeetingRequest m) =>
        !string.IsNullOrWhiteSpace(m.OutcomeFa) || !string.IsNullOrWhiteSpace(m.MinutesDecisionsFa)
        || !string.IsNullOrWhiteSpace(m.MinutesTopicsFa) || !string.IsNullOrWhiteSpace(m.MinutesAgreementsFa);

    public static bool HasAttendance(ParentMeetingRequest m) =>
        m.Attendance != ParentMeetingAttendance.NotRecorded;

    /// <summary>OR-07.2.3: زمان واقعی شروع/پایان ثبت شده است؟</summary>
    public static bool HasActualTiming(ParentMeetingRequest m) => m.ActualStartUtc is not null && m.ActualEndUtc is not null;

    /// <summary>OR-07.2.3: حضور فردی حداقل یکی از شرکت‌کنندگان ثبت شده است؟</summary>
    public static bool HasIndividualAttendance(ParentMeetingRequest m) =>
        m.TeacherAttendance != ParentMeetingAttendance.NotRecorded
        || m.ParentAttendance != ParentMeetingAttendance.NotRecorded
        || m.StudentAttendance != ParentMeetingAttendance.NotRecorded;

    /// <summary>صورت‌جلسه ناقص است؟ (خاتمه‌یافته اما بدون محتوای صورت‌جلسه/حضور/زمان واقعی/حضور فردی)</summary>
    public static bool IsMinutesIncomplete(ParentMeetingRequest m) =>
        m.Status == ParentMeetingStatus.Completed
        && (!HasMinutesContent(m) || !HasAttendance(m) || !HasActualTiming(m) || !HasIndividualAttendance(m));

    /// <summary>صورت‌جلسه کامل است؟ (خاتمه‌یافته و دارای محتوا، حضور کلی، زمان واقعی و حضور فردی)</summary>
    public static bool HasCompleteMinutes(ParentMeetingRequest m) =>
        m.Status == ParentMeetingStatus.Completed && HasMinutesContent(m) && HasAttendance(m)
        && HasActualTiming(m) && HasIndividualAttendance(m);

    /// <summary>
    /// وضعیت کامل‌بودن یکپارچه (برای نمایش صحیح در همهٔ صفحات).
    /// ورودی اختیاری `actions`: اقدامات پیگیری همان جلسه — برای تفکیک «مصوبات باز» / «مصوبات تکمیل‌شده».
    /// </summary>
    public static ParentMeetingCompleteness Classify(ParentMeetingRequest m, DateTime nowUtc,
        IEnumerable<MeetingFollowUpAction>? actions = null)
    {
        if (m.Status == ParentMeetingStatus.Cancelled || m.Status == ParentMeetingStatus.Rejected)
            return ParentMeetingCompleteness.Cancelled;

        if (m.Status == ParentMeetingStatus.Completed)
        {
            if (IsMinutesIncomplete(m)) return ParentMeetingCompleteness.HeldIncomplete;
            var list = actions?.Where(a => a.MeetingId == m.Id && !a.IsDeleted).ToList();
            if (list is { Count: > 0 })
                return list.All(a => FollowUpWorkflow.IsFinal(a.Status))
                    ? ParentMeetingCompleteness.ActionsCompleted : ParentMeetingCompleteness.OpenActions;
            return ParentMeetingCompleteness.HeldComplete;
        }

        if (m.Status is ParentMeetingStatus.TimeProposed or ParentMeetingStatus.Rescheduled)
            return ParentMeetingCompleteness.AwaitingConfirmation;

        if (m.Status == ParentMeetingStatus.Accepted)
        {
            if (!ParentMeetingTimingRules.HasElapsed(m, nowUtc))
                return ParentMeetingCompleteness.Scheduled;
            return IsNoShow(m, nowUtc)
                ? ParentMeetingCompleteness.NotHeld
                : ParentMeetingCompleteness.PastNoOutcome;
        }

        return ParentMeetingCompleteness.InProgress;
    }

    /// <summary>
    /// OR-07.2.3 TASK 02: آیا جلسه «برگزار نشده / عدم حضور» است؟ (زمان گذشته + عدم حضور ثبت شده)
    /// </summary>
    public static bool IsNoShow(ParentMeetingRequest m, DateTime nowUtc) =>
        m.Status == ParentMeetingStatus.Accepted && ParentMeetingTimingRules.HasElapsed(m, nowUtc)
        && (m.Attendance == ParentMeetingAttendance.Absent
            || (m.Attendance == ParentMeetingAttendance.NotRecorded
                && m.ParentAttendance == ParentMeetingAttendance.Absent
                && m.TeacherAttendance == ParentMeetingAttendance.Absent));

    /// <summary>برچسب فارسی یکپارچه برای نمایش (همهٔ صفحات مدیر/معلم/والد از همین استفاده کنند).</summary>
    public static string ToFa(ParentMeetingCompleteness c) => c switch
    {
        ParentMeetingCompleteness.Scheduled => "زمان‌بندی شده (برگزار نشده)",
        ParentMeetingCompleteness.HeldIncomplete => "برگزارشده — صورت‌جلسه ناقص",
        ParentMeetingCompleteness.HeldComplete => "صورت‌جلسه تکمیل‌شده",
        ParentMeetingCompleteness.Cancelled => "لغوشده / ردشده",
        ParentMeetingCompleteness.AwaitingConfirmation => "در انتظار تأیید طرفین",
        ParentMeetingCompleteness.PastNoOutcome => "موعد گذشته؛ وضعیت برگزاری مشخص نشده",
        ParentMeetingCompleteness.NotHeld => "برگزار نشده / عدم حضور",
        ParentMeetingCompleteness.OpenActions => "صورت‌جلسه تکمیل‌شده — دارای مصوبات باز",
        ParentMeetingCompleteness.ActionsCompleted => "مصوبات تکمیل‌شده",
        _ => "در حال گردش",
    };

    public static string BadgeClass(ParentMeetingCompleteness c) => c switch
    {
        ParentMeetingCompleteness.HeldComplete or ParentMeetingCompleteness.ActionsCompleted => "status-active",
        ParentMeetingCompleteness.HeldIncomplete or ParentMeetingCompleteness.PastNoOutcome => "status-danger",
        ParentMeetingCompleteness.Cancelled or ParentMeetingCompleteness.NotHeld => "status-muted",
        ParentMeetingCompleteness.Scheduled => "status-info",
        ParentMeetingCompleteness.AwaitingConfirmation => "status-warning",
        ParentMeetingCompleteness.OpenActions => "status-warning",
        _ => "status-pending",
    };
}

/// <summary>پیکربندی وزن‌دهی دفتر نمرات دیجیتال هر کلاس (§5 Phase 3.2).</summary>
public class GradebookConfig : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }

    /// <summary>درصد وزن هر گروه از ۱۰۰ (پیش‌فرض: تکالیف ۳۰، امتحان ۵۰، فعالیت ۱۰، مستمر ۱۰).</summary>
    public int HomeworkWeight { get; set; } = 30;
    public int ExamWeight { get; set; } = 50;
    public int ParticipationWeight { get; set; } = 10;
    public int ContinuousWeight { get; set; } = 10;

    public int TotalWeight => HomeworkWeight + ExamWeight + ParticipationWeight + ContinuousWeight;
}