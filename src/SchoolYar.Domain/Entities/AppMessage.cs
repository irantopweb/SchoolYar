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