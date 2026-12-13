namespace SchoolYar.Domain.Entities;

public enum ErrorStatus
{
    New = 0,
    Investigating = 1,
    Resolved = 2,
}

/// <summary>خطاهای ثبت‌شده سرور با کد رهگیری برای پنل مدیر فنی.</summary>
public class ErrorLog
{
    public long Id { get; set; }
    /// <summary>کد رهگیری یکتا که به کاربر هم نمایش داده می‌شود.</summary>
    public Guid ErrorId { get; set; } = Guid.NewGuid();
    public DateTime OccurredAt { get; set; }
    public Guid? UserId { get; set; }
    public string? Path { get; set; }
    public string? HttpMethod { get; set; }
    public string ExceptionType { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? StackTrace { get; set; }
    public string AppVersion { get; set; } = string.Empty;
    public string? CorrelationId { get; set; }
    public ErrorStatus Status { get; set; } = ErrorStatus.New;
    public string? ResolutionNote { get; set; }
    public DateTime? ResolvedAt { get; set; }
}