using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

public enum MessageType
{
    /// <summary>اطلاع‌رسانی سیستمی (رخداد گردش‌کار و…)</summary>
    System = 0,
    /// <summary>اطلاعیه امنیتی/حیاتی</summary>
    Security = 1,
    /// <summary>وظیفه/اقدام موردنیاز کاربر</summary>
    Task = 2,
    // ---------- Phase 3: انواع اعلان یکپارچه ----------
    /// <summary>انتشار تکلیف</summary>
    HomeworkPublished = 3,
    /// <summary>نزدیک شدن مهلت تکلیف</summary>
    HomeworkDeadline = 4,
    /// <summary>تصحیح تکلیف / انتشار نمره</summary>
    HomeworkGraded = 5,
    /// <summary>درخواست اصلاح تکلیف</summary>
    HomeworkReturned = 6,
    /// <summary>شروع کلاس مجازی</summary>
    VirtualClassStarted = 7,
    /// <summary>تغییر برنامه کلاس</summary>
    ScheduleChanged = 8,
    /// <summary>انتشار نمره امتحان</summary>
    GradePublished = 9,
    /// <summary>انتشار کارنامه</summary>
    ReportCardPublished = 10,
    /// <summary>ایجاد/تغییر/لغو رویداد تقویم</summary>
    CalendarEvent = 11,
    /// <summary>اطلاعیه مدرسه</summary>
    SchoolAnnouncement = 12,
}

public static class MessageTypeFa
{
    public static string ToFa(MessageType t) => t switch
    {
        MessageType.System => "سیستمی",
        MessageType.Security => "امنیتی",
        MessageType.Task => "اقدام موردنیاز",
        MessageType.HomeworkPublished => "تکلیف جدید",
        MessageType.HomeworkDeadline => "مهلت تکلیف",
        MessageType.HomeworkGraded => "تصحیح تکلیف",
        MessageType.HomeworkReturned => "درخواست اصلاح",
        MessageType.VirtualClassStarted => "کلاس مجازی",
        MessageType.ScheduleChanged => "تغییر برنامه",
        MessageType.GradePublished => "انتشار نمره",
        MessageType.ReportCardPublished => "کارنامه",
        MessageType.CalendarEvent => "رویداد",
        MessageType.SchoolAnnouncement => "اطلاعیه مدرسه",
        _ => t.ToString(),
    };

    public static string Icon(MessageType t) => t switch
    {
        MessageType.Security => "bi-shield-exclamation",
        MessageType.Task => "bi-list-check",
        MessageType.HomeworkPublished or MessageType.HomeworkDeadline or MessageType.HomeworkGraded or MessageType.HomeworkReturned => "bi-journal-text",
        MessageType.VirtualClassStarted => "bi-camera-video",
        MessageType.ScheduleChanged => "bi-calendar-week",
        MessageType.GradePublished or MessageType.ReportCardPublished => "bi-award",
        MessageType.CalendarEvent => "bi-calendar-event",
        MessageType.SchoolAnnouncement => "bi-megaphone",
        _ => "bi-info-circle",
    };
}

/// <summary>پیام صندوق ورودی کاربر؛ ماندگار و مستقل از Web Push.</summary>
public class AppMessage : ISchoolScoped
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SchoolId { get; set; }
    public Guid RecipientUserId { get; set; }
    /// <summary>null یعنی ارسال از طرف سیستم.</summary>
    public Guid? SenderUserId { get; set; }
    public MessageType Type { get; set; } = MessageType.System;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    /// <summary>لینک داخلی به رکورد مرتبط (اختیاری).</summary>
    public string? LinkUrl { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool IsRead { get; set; }
    public DateTime? ReadAt { get; set; }
    /// <summary>کلید یکتاسازی برای جلوگیری از اعلان تکراری.</summary>
    public string? DedupeKey { get; set; }
}