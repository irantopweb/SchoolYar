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