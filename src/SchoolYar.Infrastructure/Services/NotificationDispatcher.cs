using Microsoft.Extensions.Logging;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Infrastructure.Services;

/// <summary>پیام اعلان یکپارچه (مستقل از مسیر ارسال).</summary>
public sealed record NotificationMessage(
    MessageType Type,
    string Title,
    string Body,
    string? LinkUrl = null,
    string? DedupeKey = null);

/// <summary>
/// کانال ارسال اعلان. زیرساخت اتصال آینده به پیامک/ایمیل: کانال‌های جدید ( SmsChannel،
/// EmailChannel ) بدون تغییر در کد فراخوان اضافه می‌شوند. در محیط توسعه فقط کانال
/// داخلی (صندوق پیام) فعال است و هیچ پیامک/ایمیل واقعی ارسال نمی‌شود.
/// </summary>
public interface INotificationChannel
{
    string Name { get; }
    bool IsEnabled { get; }
    Task SendAsync(Guid schoolId, Guid recipientUserId, NotificationMessage message, CancellationToken ct = default);
}

/// <summary>ذخیره در صندوق پیام داخلی (AppMessage) — کانال پیش‌فرض و همیشه فعال.</summary>
public sealed class InAppNotificationChannel(IMessageService messages) : INotificationChannel
{
    public string Name => "InApp";
    public bool IsEnabled => true;

    public Task SendAsync(Guid schoolId, Guid recipientUserId, NotificationMessage message, CancellationToken ct = default) =>
        messages.SendAsync(schoolId, recipientUserId, message.Title, message.Body,
            message.Type, message.LinkUrl, message.DedupeKey);
}

/// <summary>
/// توزیع‌کنندهٔ اعلان: پیام را برای هر گیرنده از طریق همهٔ کانال‌های فعال ارسال می‌کند.
/// خطای یک کانال مانع کانال‌های دیگر نمی‌شود (خطا فقط لاگ می‌شود).
/// </summary>
public interface INotificationDispatcher
{
    Task NotifyAsync(Guid schoolId, IEnumerable<Guid> recipientUserIds, NotificationMessage message, CancellationToken ct = default);
    Task NotifyAsync(Guid schoolId, Guid recipientUserId, NotificationMessage message, CancellationToken ct = default);
}

public sealed class NotificationDispatcher(
    IEnumerable<INotificationChannel> channels,
    ILogger<NotificationDispatcher> logger) : INotificationDispatcher
{
    public async Task NotifyAsync(Guid schoolId, IEnumerable<Guid> recipientUserIds, NotificationMessage message, CancellationToken ct = default)
    {
        foreach (var userId in recipientUserIds.Distinct())
            await NotifyAsync(schoolId, userId, message, ct);
    }

    public async Task NotifyAsync(Guid schoolId, Guid recipientUserId, NotificationMessage message, CancellationToken ct = default)
    {
        foreach (var channel in channels.Where(c => c.IsEnabled))
        {
            try
            {
                await channel.SendAsync(schoolId, recipientUserId, message, ct);
            }
            catch (Exception ex)
            {
                // اعلان هرگز نباید عملیات اصلی را بشکند
                logger.LogWarning(ex, "کانال اعلان {Channel} برای کاربر {User} خطا داد.", channel.Name, recipientUserId);
            }
        }
    }
}