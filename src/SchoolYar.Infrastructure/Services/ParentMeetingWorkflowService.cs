using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Infrastructure.Services;

/// <summary>
/// OR-07.2.1 TASK 01 — سرویس مرکزی انتقال وضعیت جلسهٔ والد–معلم.
/// تنها مسیر مجاز برای تغییر وضعیت جلسه: ماشین حالت خالص (ParentMeetingWorkflow) +
/// قواعد زمان‌بندی (ParentMeetingTimingRules — رد خاتمهٔ جلسهٔ آینده) +
/// Audit + همگام‌سازی تقویم (کلید Meeting.Id، بدون رویداد تکراری).
/// </summary>
public interface IParentMeetingWorkflowService
{
    /// <summary>
    /// انتقال وضعیت جلسه با همهٔ کنترل‌های مرکزی. خروجی: (موفق؟، پیام فارسی در صورت خطا).
    /// در صورت رد، هیچ تغییری اعمال نمی‌شود.
    /// </summary>
    Task<(bool Ok, string? ErrorFa)> ChangeStatusAsync(ParentMeetingRequest meeting, ParentMeetingStatus target,
        DateTime nowUtc, string? noteFa = null, string? reasonFa = null, CancellationToken ct = default);

    /// <summary>همگام‌سازی رویداد تقویم با وضعیت فعلی جلسه (یک رویداد per Meeting.Id).</summary>
    Task SyncCalendarAsync(ParentMeetingRequest meeting, CancellationToken ct = default);
}

public sealed class ParentMeetingWorkflowService(
    SchoolYarDbContext db,
    IAuditService audit,
    ICalendarSyncService calendarSync) : IParentMeetingWorkflowService
{
    public async Task<(bool Ok, string? ErrorFa)> ChangeStatusAsync(ParentMeetingRequest meeting, ParentMeetingStatus target,
        DateTime nowUtc, string? noteFa = null, string? reasonFa = null, CancellationToken ct = default)
    {
        var before = meeting.Status;
        // ۱) گذار مجاز طبق ماشین حالت خالص
        if (!ParentMeetingWorkflow.CanTransition(before, target))
            return (false, $"گذار از «{ParentMeetingRequest.ToFa(before)}» به «{ParentMeetingRequest.ToFa(target)}» مجاز نیست.");

        // ۲) خاتمه فقط برای جلسه‌ای که زمانش گذشته (رد قطعی خاتمهٔ جلسهٔ آینده یا بی‌زمان)
        if (target == ParentMeetingStatus.Completed && !ParentMeetingTimingRules.CanMarkCompleted(meeting, nowUtc))
            return (false, ParentMeetingTimingRules.CompletionBlockReasonFa(meeting, nowUtc));

        // ۳) اعمال تغییرات وضعیت‌محور
        meeting.Status = target;
        if (target == ParentMeetingStatus.Completed) meeting.CompletedAtUtc = nowUtc;
        if (target == ParentMeetingStatus.Cancelled && !string.IsNullOrWhiteSpace(reasonFa))
            meeting.CancellationReasonFa = reasonFa.Trim();
        if (!string.IsNullOrWhiteSpace(noteFa)) meeting.ResponseNote = noteFa.Trim();
        meeting.RespondedAtUtc = nowUtc;

        await db.SaveChangesAsync(ct);

        // ۴) Audit
        await audit.LogAsync(nameof(ParentMeetingRequest), meeting.Id.ToString(), AuditAction.StatusChange,
            summaryFa: $"جلسهٔ والد–معلم «{meeting.Student?.FirstName ?? "دانش‌آموز"}»: وضعیت {ParentMeetingRequest.ToFa(before)} → {ParentMeetingRequest.ToFa(target)}" +
                       (string.IsNullOrWhiteSpace(noteFa) ? "" : $" — یادداشت: {noteFa.Trim()}") +
                       (string.IsNullOrWhiteSpace(reasonFa) ? "" : $" — دلیل: {reasonFa.Trim()}"),
            schoolId: meeting.SchoolId);

        // ۵) همگام‌سازی تقویم (همان رویداد، بدون تکرار)
        await SyncCalendarAsync(meeting, ct);
        return (true, null);
    }

    public async Task SyncCalendarAsync(ParentMeetingRequest meeting, CancellationToken ct = default)
    {
        var studentName = meeting.Student is not null
            ? meeting.Student.FirstName + " " + meeting.Student.LastName
            : "دانش‌آموز";
        var title = $"جلسه والد–معلم: {studentName}";
        // فقط وضعیت‌های «زمان‌بندی‌شده» رویداد Planned دارند؛ Completed رویداد را به Completedstatus نمی‌بریم (تقویم فعال می‌ماند) اما
        // لغو/رد → Cancelled رویداد؛ TimeProposed بدون زمان تأییدشده → بدون رویداد.
        var active = meeting.Status is ParentMeetingStatus.Accepted or ParentMeetingStatus.Completed
                     or ParentMeetingStatus.Rescheduled or ParentMeetingStatus.TimeProposed;
        // OR-07.2.2 TASK 05: دانش‌آموز فقط در صورت «دعوت صریح» (حضور ثبت‌شدهٔ دانش‌آموز) رویداد جلسه را می‌بیند
        var studentInvited = meeting.StudentAttendance == ParentMeetingAttendance.Present;
        await calendarSync.SyncParentMeetingAsync(meeting.SchoolId, meeting.Id, title,
            meeting.TeacherStaffId, meeting.StudentId, meeting.ScheduledStartUtc, meeting.ScheduledEndUtc,
            active: active && meeting.ScheduledStartUtc is not null, ct, studentInvited);
    }
}
