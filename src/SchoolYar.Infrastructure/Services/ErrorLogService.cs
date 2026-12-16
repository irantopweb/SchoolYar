using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Infrastructure.Services;

public interface IErrorLogService
{
    Task<ErrorLog> RecordAsync(Exception exception, string? path, string? method, Guid? userId, string appVersion);
}

/// <summary>
/// ثبت خطاهای متمرکز در پایگاه داده؛ اگر خود دیتابیس در دسترس نباشد،
/// خطا از طریق ILogger (file logging) ثبت می‌شود تا از دست نرود (بند 14.10).
/// </summary>
public class ErrorLogService(SchoolYarDbContext db, Microsoft.Extensions.Logging.ILogger<ErrorLogService> logger) : IErrorLogService
{
    public async Task<ErrorLog> RecordAsync(Exception exception, string? path, string? method, Guid? userId, string appVersion)
    {
        var entry = new ErrorLog
        {
            ErrorId = Guid.NewGuid(),
            OccurredAt = DateTime.UtcNow,
            UserId = userId,
            Path = path is null ? null : path.Length > 500 ? path[..500] : path,
            HttpMethod = method,
            ExceptionType = exception.GetType().FullName ?? exception.GetType().Name,
            Message = exception.Message.Length > 2000 ? exception.Message[..2000] : exception.Message,
            StackTrace = exception.StackTrace is null ? null : exception.StackTrace.Length > 4000 ? exception.StackTrace[..4000] : exception.StackTrace,
            AppVersion = appVersion,
            CorrelationId = Activity.Current?.Id,
        };

        try
        {
            // در مسیر خطا، سایر تغییرات معلق tracker هرگز commit نمی‌شوند؛
            // آن‌ها را detach کن تا این Save آن‌ها را دوباره flush نکند
            // (مثلاً insert تکراری پیام که 2601 دوم می‌سازد و لاگ خطا را با خودش rollback می‌کند).
            foreach (var tracked in db.ChangeTracker.Entries().ToList())
                if (tracked.State != EntityState.Unchanged && tracked.State != EntityState.Detached)
                    tracked.State = EntityState.Detached;

            db.ErrorLogs.Add(entry);
            await db.SaveChangesAsync();
        }
        catch (Exception dbEx)
        {
            logger.LogError(dbEx, "ذخیره خطا در پایگاه داده ناموفق بود. خطای اصلی: {Message}", exception.Message);
        }

        return entry;
    }
}