using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Infrastructure.Services;

public interface IMessageService
{
    Task SendAsync(Guid schoolId, Guid recipientUserId, string title, string body,
        MessageType type = MessageType.System, string? linkUrl = null, string? dedupeKey = null);
    Task<int> UnreadCountAsync(Guid userId);
    Task MarkReadAsync(Guid messageId, Guid userId);
}

/// <summary>
/// صندوق پیام داخلی؛ با DedupeKey از اعلان تکراری جلوگیری می‌کند (بند 12.05).
/// </summary>
public class MessageService(SchoolYarDbContext db) : IMessageService
{
    public async Task SendAsync(Guid schoolId, Guid recipientUserId, string title, string body,
        MessageType type = MessageType.System, string? linkUrl = null, string? dedupeKey = null)
    {
        if (dedupeKey is not null)
        {
            // IgnoreQueryFilters: بررسی یکتایی نباید تحت فیلترهای سراسری قرار گیرد
            // (ایندکس یکتای خودش فیلتر نمی‌شود)؛ در غیر این صورت پیام موجود
            // به‌جای skip ایدمپوتن، خطای 2601 ایجاد می‌کند.
            var exists = await db.Messages.IgnoreQueryFilters()
                .AnyAsync(m => m.DedupeKey == dedupeKey && m.RecipientUserId == recipientUserId);
            if (exists) return;
        }

        var message = new AppMessage
        {
            SchoolId = schoolId,
            RecipientUserId = recipientUserId,
            SenderUserId = null,
            Type = type,
            Title = title,
            Body = body,
            LinkUrl = linkUrl,
            CreatedAt = DateTime.UtcNow,
            DedupeKey = dedupeKey,
        };
        db.Messages.Add(message);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (dedupeKey is not null && IsDuplicateKeyViolation(ex))
        {
            // رقابت یا باقی‌ماندهٔ tracker: ایندکس یکتا وجود پیام را تأیید می‌کند — skip ایدمپوتن
            db.Entry(message).State = EntityState.Detached;
        }
    }

    private static bool IsDuplicateKeyViolation(DbUpdateException ex) =>
        ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 };

    public async Task<int> UnreadCountAsync(Guid userId) =>
        await db.Messages.CountAsync(m => m.RecipientUserId == userId && !m.IsRead);

    public async Task MarkReadAsync(Guid messageId, Guid userId)
    {
        var message = await db.Messages.FirstOrDefaultAsync(m => m.Id == messageId && m.RecipientUserId == userId);
        if (message is null || message.IsRead) return;
        message.IsRead = true;
        message.ReadAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }
}