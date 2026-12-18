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

    public static string ToFa(ParentMeetingStatus s) => s switch
    {
        ParentMeetingStatus.Requested => "درخواست شده",
        ParentMeetingStatus.UnderReview => "در حال بررسی",
        ParentMeetingStatus.Accepted => "تأیید شده",
        ParentMeetingStatus.Rescheduled => "زمان‌یابی مجدد",
        ParentMeetingStatus.Rejected => "رد شده",
        ParentMeetingStatus.Completed => "برگزار شده",
        ParentMeetingStatus.Cancelled => "لغو شده",
        _ => s.ToString(),
    };

    public static string BadgeClass(ParentMeetingStatus s) => s switch
    {
        ParentMeetingStatus.Accepted => "status-active",
        ParentMeetingStatus.Completed => "status-info",
        ParentMeetingStatus.Rejected or ParentMeetingStatus.Cancelled => "status-danger",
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