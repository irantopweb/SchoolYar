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
            var exists = await db.Messages.AnyAsync(m => m.DedupeKey == dedupeKey && m.RecipientUserId == recipientUserId);
            if (exists) return;
        }

        db.Messages.Add(new AppMessage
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
        });
        await db.SaveChangesAsync();
    }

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