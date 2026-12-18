using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Infrastructure.Services;

/// <summary>
/// همگام‌سازی خودکار رویدادهای تقویم از ماژول‌های اصلی (تکالیف/جلسات مجازی/آزمون‌ها).
/// با ایندکس یکتای (Source, SourceId) از تولید رویداد تکراری جلوگیری می‌شود؛
/// تغییر یا لغو در ماژول اصلی مستقیماً در تقویم منعکس می‌گردد.
/// </summary>
public interface ICalendarSyncService
{
    Task SyncHomeworkDeadlineAsync(Guid schoolId, Guid homeworkId, string titleFa,
        DateTime? dueUtc, bool active, string audienceCsv, CancellationToken ct = default);
    Task SyncVirtualSessionAsync(Guid schoolId, Guid sessionId, string titleFa,
        DateTime startUtc, DateTime? endUtc, bool active, string audienceCsv, CancellationToken ct = default);
}

public sealed class CalendarSyncService(SchoolYarDbContext db) : ICalendarSyncService
{
    public async Task SyncHomeworkDeadlineAsync(Guid schoolId, Guid homeworkId, string titleFa,
        DateTime? dueUtc, bool active, string audienceCsv, CancellationToken ct = default)
    {
        if (dueUtc is null) { await CancelAsync(schoolId, CalendarEventSource.Homework, homeworkId, ct); return; }
        await UpsertAsync(schoolId, CalendarEventSource.Homework, homeworkId,
            $"مهلت تحویل: {titleFa}", CalendarEventCategory.HomeworkDeadline,
            dueUtc.Value, dueUtc.Value.AddHours(1), active, audienceCsv, ct);
    }

    public async Task SyncVirtualSessionAsync(Guid schoolId, Guid sessionId, string titleFa,
        DateTime startUtc, DateTime? endUtc, bool active, string audienceCsv, CancellationToken ct = default)
    {
        await UpsertAsync(schoolId, CalendarEventSource.VirtualSession, sessionId,
            $"کلاس مجازی: {titleFa}", CalendarEventCategory.VirtualClass,
            startUtc, endUtc ?? startUtc.AddHours(1), active, audienceCsv, ct);
    }

    private async Task UpsertAsync(Guid schoolId, CalendarEventSource source, Guid sourceId,
        string title, CalendarEventCategory category, DateTime startUtc, DateTime endUtc,
        bool active, string audienceCsv, CancellationToken ct)
    {
        var existing = await db.SchoolCalendarEvents.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.SchoolId == schoolId && e.Source == source && e.SourceId == sourceId && !e.IsDeleted, ct);
        if (existing is null)
        {
            db.SchoolCalendarEvents.Add(new SchoolCalendarEvent
            {
                SchoolId = schoolId,
                Title = title,
                Category = category,
                StartUtc = startUtc,
                EndUtc = endUtc,
                AudienceCsv = audienceCsv,
                ColorHex = CalendarRules.DefaultColor(category),
                Status = active ? CalendarEventStatus.Planned : CalendarEventStatus.Cancelled,
                Source = source,
                SourceId = sourceId,
            });
        }
        else
        {
            existing.Title = title;
            existing.StartUtc = startUtc;
            existing.EndUtc = endUtc;
            existing.AudienceCsv = audienceCsv;
            existing.ColorHex = CalendarRules.DefaultColor(category);
            existing.Status = active ? CalendarEventStatus.Planned : CalendarEventStatus.Cancelled;
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task CancelAsync(Guid schoolId, CalendarEventSource source, Guid sourceId, CancellationToken ct)
    {
        var existing = await db.SchoolCalendarEvents.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.SchoolId == schoolId && e.Source == source && e.SourceId == sourceId && !e.IsDeleted, ct);
        if (existing is not null && existing.Status != CalendarEventStatus.Cancelled)
        {
            existing.Status = CalendarEventStatus.Cancelled;
            await db.SaveChangesAsync(ct);
        }
    }
}