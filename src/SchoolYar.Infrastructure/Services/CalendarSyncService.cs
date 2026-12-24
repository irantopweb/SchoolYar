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
    /// <summary>همگام‌سازی مصاحبهٔ پذیرش در تقویم مدرسه (Phase 7.1.4 §4).</summary>
    Task SyncAdmissionInterviewAsync(Guid schoolId, Guid sessionId, string titleFa,
        DateTime startUtc, DateTime? endUtc, bool active, CancellationToken ct = default);
    /// <summary>همگام‌سازی آزمون ورودی در تقویم مدرسه (Phase 7.1.4 §6).</summary>
    Task SyncAdmissionExamAsync(Guid schoolId, Guid examId, string titleFa,
        DateTime? examAtUtc, bool active, CancellationToken ct = default);

    /// <summary>همگام‌سازی آزمون ارزشیابی در تقویم مدرسه (Operational Readiness — TASK 04).</summary>
    Task SyncExamAsync(Guid schoolId, Guid examId, string titleFa,
        DateTime? examAtUtc, bool active, string audienceCsv, CancellationToken ct = default);

    /// <summary>همگام‌سازی استثنای ساعت‌بندی (تعطیلی/امتحانات/تغییر موقت) در تقویم مدرسه (OR-06 TASK 03).</summary>
    Task SyncBellOverrideAsync(Guid schoolId, Guid overrideId, string titleFa, BellScheduleOverrideKind kind,
        DateTime fromDate, DateTime toDate, bool active, CancellationToken ct = default);

    /// <summary>
    /// OR-07.1 TASK 02: همگام‌سازی جلسهٔ والد–معلم در تقویم مدرسه.
    /// Dedupe با کلید یکتای (Source=ParentMeeting, SourceId=meeting.Id) — دو جلسهٔ متفاوت برای یک دانش‌آموز
    /// دو رویداد مستقل می‌سازند و تغییر ساعت/لغو همان رویداد را به‌روزرسانی می‌کند (بدون تکرار).
    /// </summary>
    Task SyncParentMeetingAsync(Guid schoolId, Guid meetingId, string titleFa, Guid? teacherStaffId,
        Guid? studentId, DateTime? startUtc, DateTime? endUtc, bool active, CancellationToken ct = default,
        bool studentInvited = false);

    /// <summary>
    /// OR-08.2 TASK 04/05: همگام‌سازی جلسهٔ مشاوره در تقویم — عنوان عمومی (بدون افشای موضوع محرمانه)،
    /// فقط برای کادر (Staff)؛ کاربر دیگری آن را نمی‌بیند. Dedupe با (Source=Counseling, SourceId=sessionId).
    /// </summary>
    Task SyncCounselingSessionAsync(Guid schoolId, Guid sessionId, string publicTitleFa,
        DateTime? startUtc, DateTime? endUtc, bool active, CancellationToken ct = default);
}

public sealed class CalendarSyncService(SchoolYarDbContext db) : ICalendarSyncService
{
    public async Task SyncHomeworkDeadlineAsync(Guid schoolId, Guid homeworkId, string titleFa,
        DateTime? dueUtc, bool active, string audienceCsv, CancellationToken ct = default)
    {
        if (dueUtc is null) { await CancelAsync(schoolId, CalendarEventSource.Homework, homeworkId, ct); return; }
        // OR-07.2 TASK 07: کوتاه‌شناسهٔ تکلیف در عنوان — تکالیف هم‌نام قابل تفکیک نمایش داده شوند (رکورد حذف نمی‌شود)
        var shortCode = SchoolYar.Domain.Entities.HomeworkRules.ShortCode(homeworkId);
        await UpsertAsync(schoolId, CalendarEventSource.Homework, homeworkId,
            $"مهلت تحویل: {titleFa} ({shortCode})", CalendarEventCategory.HomeworkDeadline,
            dueUtc.Value, dueUtc.Value.AddHours(1), active, audienceCsv, ct);
    }

    public async Task SyncVirtualSessionAsync(Guid schoolId, Guid sessionId, string titleFa,
        DateTime startUtc, DateTime? endUtc, bool active, string audienceCsv, CancellationToken ct = default)
    {
        await UpsertAsync(schoolId, CalendarEventSource.VirtualSession, sessionId,
            $"کلاس مجازی: {titleFa}", CalendarEventCategory.VirtualClass,
            startUtc, endUtc ?? startUtc.AddHours(1), active, audienceCsv, ct);
    }

    public async Task SyncAdmissionInterviewAsync(Guid schoolId, Guid sessionId, string titleFa,
        DateTime startUtc, DateTime? endUtc, bool active, CancellationToken ct = default)
    {
        // مخاطب: کادر (دادهٔ پذیرش حساس است — در تقویم عمومی دانش‌آموز/والدین نمایش داده نمی‌شود)
        await UpsertAsync(schoolId, CalendarEventSource.AdmissionInterview, sessionId,
            $"مصاحبه پذیرش: {titleFa}", CalendarEventCategory.AdmissionInterview,
            startUtc, endUtc ?? startUtc.AddMinutes(30), active, "Staff", ct);
    }

    public async Task SyncAdmissionExamAsync(Guid schoolId, Guid examId, string titleFa,
        DateTime? examAtUtc, bool active, CancellationToken ct = default)
    {
        if (examAtUtc is null) { await CancelAsync(schoolId, CalendarEventSource.AdmissionExam, examId, ct); return; }
        await UpsertAsync(schoolId, CalendarEventSource.AdmissionExam, examId,
            $"آزمون ورودی: {titleFa}", CalendarEventCategory.AdmissionExam,
            examAtUtc.Value, examAtUtc.Value.AddHours(2), active, "Staff", ct);
    }

    public async Task SyncExamAsync(Guid schoolId, Guid examId, string titleFa,
        DateTime? examAtUtc, bool active, string audienceCsv, CancellationToken ct = default)
    {
        if (examAtUtc is null) { await CancelAsync(schoolId, CalendarEventSource.Exam, examId, ct); return; }
        await UpsertAsync(schoolId, CalendarEventSource.Exam, examId,
            $"آزمون: {titleFa}", CalendarEventCategory.Exam,
            examAtUtc.Value, examAtUtc.Value.AddHours(2), active, audienceCsv, ct);
    }

    public async Task SyncBellOverrideAsync(Guid schoolId, Guid overrideId, string titleFa, BellScheduleOverrideKind kind,
        DateTime fromDate, DateTime toDate, bool active, CancellationToken ct = default)
    {
        var category = kind switch
        {
            BellScheduleOverrideKind.Holiday => CalendarEventCategory.Holiday,
            BellScheduleOverrideKind.Exam => CalendarEventCategory.Exam,
            _ => CalendarEventCategory.Administrative,
        };
        var startUtc = SchoolYar.Domain.Services.PersianDateHelper.LocalToUtc(fromDate.Date);
        var endUtc = SchoolYar.Domain.Services.PersianDateHelper.LocalToUtc(toDate.Date.AddDays(1));
        var title = $"{BellScheduleOverrideKindFa.ToFa(kind)}: {titleFa}";
        await UpsertAsync(schoolId, CalendarEventSource.BellOverride, overrideId, title, category,
            startUtc, endUtc, active, "All", ct);
    }

    public async Task SyncParentMeetingAsync(Guid schoolId, Guid meetingId, string titleFa, Guid? teacherStaffId,
        Guid? studentId, DateTime? startUtc, DateTime? endUtc, bool active, CancellationToken ct = default,
        bool studentInvited = false)
    {
        // لغو یا نبود زمان: رویداد موجود (در صورت وجود) به Cancelled تغییریافته و بازگشت
        if (!active || startUtc is null)
        {
            await CancelAsync(schoolId, CalendarEventSource.ParentMeeting, meetingId, ct);
            return;
        }
        // OR-07.2.2 TASK 05: جلسهٔ خصوصی والد–معلم به‌صورت پیش‌فرض برای دانش‌آموز نمایش داده نمی‌شود.
        // مخاطب: والدین، معلم و کادر (Staff)؛ دانش‌آموز فقط در صورت «دعوت صریح» (studentInvited = حضور ثبت‌شدهٔ دانش‌آموز).
        var audience = "Parent,Teacher,Staff" + (studentInvited ? ",StudentRole" : "");
        await UpsertAsync(schoolId, CalendarEventSource.ParentMeeting, meetingId,
            titleFa, CalendarEventCategory.ParentMeeting,
            startUtc.Value, endUtc ?? startUtc.Value.AddHours(1), true, audience, ct);
    }

    public async Task SyncCounselingSessionAsync(Guid schoolId, Guid sessionId, string publicTitleFa,
        DateTime? startUtc, DateTime? endUtc, bool active, CancellationToken ct = default)
    {
        if (!active || startUtc is null)
        {
            await CancelAsync(schoolId, CalendarEventSource.Counseling, sessionId, ct);
            return;
        }
        // فقط کادر (Staff) — دانش‌آموز/والد/معلم رویداد جلسهٔ مشاوره را نمی‌بینند (محرمانگی موضوع).
        await UpsertAsync(schoolId, CalendarEventSource.Counseling, sessionId,
            publicTitleFa, CalendarEventCategory.Counseling,
            startUtc.Value, endUtc ?? startUtc.Value.AddHours(1), true, "Staff", ct);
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